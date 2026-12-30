using System;
using System.Collections.Generic;
using System.Linq;
using FMOD;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    internal enum GooCue { ClogRise, ClogStrain, Cough, Blow, Burst }

    /// <summary>The goo's own sounds (plan-goo-sound), local to whoever sees their event: nothing is sent. Without the
    /// recordings the caller plays the game's sound instead.</summary>
    internal static class GooSounds
    {
        private struct Splatting
        {
            internal GooSize Size;
            internal Vector3 At;
            internal float Level;
        }

        private static readonly SoundCaps Caps = new SoundCaps();
        private static readonly int[] Last = new int[OwnSounds.Files.Length];
        private static readonly List<Splatting> Waiting = new List<Splatting>();
        private static readonly List<float> Ending = new List<float>();
        private static Channel _rumble;
        private static float _fade;
        private static bool _rumbling, _broken;

        private static readonly Channel[] Bubbles = new Channel[GooSoundRules.MostBubbles];
        private static readonly int[] Bubbling = new int[GooSoundRules.MostBubbles];
        private static readonly List<(float Away, Puddle Puddle)> Near = new List<(float, Puddle)>();

        // The sources on the goo masses.
        private static readonly BubbleSpot[] Masses = new BubbleSpot[GooSoundRules.MostMasses];
        private static readonly Channel[] MassChannels = new Channel[GooSoundRules.MostMasses];
        private static readonly float[] MassFades = new float[GooSoundRules.MostMasses];
        private static readonly int[] MassPieces = new int[GooSoundRules.MostMasses];
        private static readonly float[] MassPitches = new float[GooSoundRules.MostMasses];
        private static readonly double[] MassStarts = new double[GooSoundRules.MostMasses];
        private static readonly List<BubbleSpot> Found = new List<BubbleSpot>(128);
        private static readonly List<Vector3> Players = new List<Vector3>(4);
        private static readonly List<(Vector3 At, float R)> Patches = new List<(Vector3, float)>(8);
        private static float _look;
        private static uint _massSeed;
        private static bool _massSeeded;

        // For the self-test.
        private static readonly int[] Played = new int[OwnSounds.Files.Length];
        private static int _most, _rumbles, _bubbles, _masses;
        /// <summary>How often each cue came this leak, and after them how often the rumble started.</summary>
        internal static readonly int[] Cued = new int[6];
        /// <summary>Game events played because there were no own sounds.</summary>
        internal static int Fallbacks;

        private static bool Usable => OwnSounds.Ready && !_broken;

        /// <summary>A new leak.</summary>
        internal static void Begin()
        {
            _broken = false;
            Waiting.Clear();
            _rumbling = false;
            _massSeeded = false;
            _look = 0f;
            Array.Clear(Cued, 0, Cued.Length);
        }

        // ------------------------------------------------------------------ the eruption's

        /// <summary>One of the eruption's cues at a place; strength 0 to 1, for a burst its blobs / 5.</summary>
        internal static void Cue(GooCue cue, Vector3 at, float strength)
        {
            Cued[(int)cue]++;
            switch (cue)
            {
                case GooCue.ClogRise: Gurgle(at, strength); break;
                case GooCue.ClogStrain: Strain(at, strength); break;
                case GooCue.Cough: Burp(at, strength); break;
                case GooCue.Blow: Blow(); break;
                case GooCue.Burst: Burst(at, Mathf.RoundToInt(strength * 5f), at.y < 120f); break;
            }
        }

        internal static void Gurgle(Vector3 at, float strength) => Try(() => Shot(GooSoundRules.Gurgle(strength), at));
        internal static void Strain(Vector3 at, float strength) => Try(() => Shot(GooSoundRules.Strain(strength), at));
        internal static void Burp(Vector3 at, float strength) => Try(() => Shot(GooSoundRules.Burp(strength), at));

        internal static void Blow() => Try(() =>
        {
            var at = new Vector3((float)GooPlan.PlantX, (float)GooPlan.Chimneys[0].Y, (float)GooPlan.PlantZ);
            Shot(GooSoundRules.Blow, at, dull: GooView.CameraDistance(at) > GooSoundRules.BlowDull);
        });

        /// <summary><paramref name="thin"/>: from one of the thin stacks.</summary>
        internal static void Burst(Vector3 at, int blobs, bool thin) => Try(() => Shot(GooSoundRules.Burst(blobs, thin), at));

        /// <summary>On while the level is over 0; it fades up and down by itself.</summary>
        internal static void Rumble(float level)
        {
            if (level > 0f && !_rumbling) Cued[5]++;
            _rumbling = level > 0f;
        }

        // ------------------------------------------------------------------ on the ground

        /// <summary>A blob has come down. False when the game's sound should be played instead.</summary>
        internal static bool Landed(Flying one)
        {
            if (!Usable) return false;
            if (one.Kind == Landing.Water) Try(() => Shot(GooSoundRules.Splash, one.To));
            else Splat(SizeOf(one.Blob), one.To);
            return Usable;
        }

        // The plan's blobs are deep or not: none is small.
        private static GooSize SizeOf(GooBlob blob) => blob.Deep ? GooSize.Big : GooSize.Normal;

        internal static void Trail(Vector3 at) => Splat(GooSize.Small, at, GooSoundRules.TrailLevel);
        internal static void Fell(Vector3 at) => Splat(GooSize.Small, at, GooSoundRules.LandLevel);
        internal static void Slip(Vector3 at) => Splat(GooSize.Small, at, GooSoundRules.SlipLevel);

        // Played with the frame, so that of those at once the bigger go first.
        private static void Splat(GooSize size, Vector3 at, float? level = null)
        {
            if (Usable) Waiting.Add(new Splatting { Size = size, At = at, Level = level ?? GooSoundRules.Splat(size).Level });
        }

        internal static void Step(Vector3 at) => Try(() => Shot(GooSoundRules.Step, at));
        internal static void Car(Vector3 at) => Try(() => Shot(GooSoundRules.Car, at));
        /// <summary>A mop's strokes come in their order; one that isn't heard isn't counted.</summary>
        internal static void Mop(Vector3 at, ref int stroke)
        {
            if (_broken) return;
            try
            {
                if (Shot(GooSoundRules.Mop, at, file: GooSoundRules.MopFile(stroke))) stroke++;
            }
            catch (Exception e) { Broke(e); }
        }

        // ------------------------------------------------------------------ the frame

        /// <summary>Every frame; <paramref name="flying"/> is null without a leak.</summary>
        internal static void Frame(IReadOnlyList<Flying> flying, double age, uint seed, float seconds)
        {
            // Not through Try: that would make a closure every frame.
            if (_broken) return;
            try { Run(flying, age, seed, seconds); }
            catch (Exception e) { Broke(e); }
        }

        private static void Run(IReadOnlyList<Flying> flying, double age, uint seed, float seconds)
        {
            if (!OwnSounds.Ready) return;
            if (Waiting.Count > 0)
            {
                foreach (var one in Waiting.OrderByDescending(w => w.Size))
                    Shot(GooSoundRules.Splat(one.Size), one.At, one.Level);
                Waiting.Clear();
            }
            if (flying != null) Whistle(flying, age, seed);
            Roll(seconds);
            Bubble();
            // They end with the leak, and with a clean-up that is done.
            Mass(flying != null && !(GooEvent.Cleaning && GooClean.Ledger.Percent >= 100), seed, seconds);
        }

        // ------------------------------------------------------------------ the goo masses

        // Loops on the nearest separate masses round the players, so goo is heard from all round.
        private static void Mass(bool alive, uint seed, float seconds)
        {
            if (!alive)
            {
                for (int i = 0; i < Masses.Length; i++) Masses[i].Leaving = true;
            }
            else
            {
                if (!_massSeeded || seed != _massSeed) Seed(seed);
                _look -= seconds;
                if (_look <= 0f)
                {
                    _look = GooSoundRules.MassLook;
                    Look();
                }
            }
            for (int i = 0; i < Masses.Length; i++)
            {
                ref var one = ref Masses[i];
                if (!one.Used) continue;
                MassFades[i] = Mathf.MoveTowards(MassFades[i], one.Leaving ? 0f : 1f, seconds / GooSoundRules.MassFade);
                if (one.Leaving && MassFades[i] <= 0f)
                {
                    OwnSounds.Stop(ref MassChannels[i]);
                    one.Used = false;
                    continue;
                }
                bool was = OwnSounds.Playing(MassChannels[i]);
                // Neighbours in the list take turns, so they differ.
                OwnSounds.Place(ref MassChannels[i], (i & 1) == 0 ? OwnSounds.Bubbles : OwnSounds.BubblesLow,
                                new Vector3((float)one.X, (float)one.Y, (float)one.Z),
                                (float)(GooSoundRules.MassVolume(MassPieces[i]) * MassFades[i] * Tuning.GooSound), MassPitches[i],
                                MassStarts[i], GooSoundRules.MassNear, GooSoundRules.MassFar);
                if (!was && OwnSounds.Playing(MassChannels[i])) _masses++;
            }
        }

        private static void Seed(uint seed)
        {
            _massSeed = seed;
            _massSeeded = true;
            var rng = new Rng(seed ^ 0xb0bb1e5u);
            for (int i = 0; i < Masses.Length; i++)
            {
                MassPitches[i] = (float)rng.Range(0.92, 1.08);
                MassStarts[i] = rng.Next01();
            }
        }

        private static void Look()
        {
            Players.Clear();
            foreach (var player in Net.LocalPlayers)
            {
                var at = player.Position;
                if (at.HasValue) Players.Add(at.Value);
            }
            for (int i = 0; i < Masses.Length; i++)
            {
                ref var one = ref Masses[i];
                if (!one.Used || one.Leaving) continue;
                var at = new Vector3((float)one.X, (float)one.Y, (float)one.Z);
                one.Away = Away(at, out one.Player);
                if (!GooSoundRules.MassStays(HasGoo(at), one.Away)) one.Leaving = true;
                else MassPieces[i] = Pieces(at);
            }
            Found.Clear();
            foreach (var player in Players)
                for (int way = 0; way < 12; way++)
                {
                    float turn = way * Mathf.PI / 6f;
                    var along = new Vector3(Mathf.Sin(turn), 0f, Mathf.Cos(turn));
                    Probe(player + along * 8f);
                    Probe(player + along * 18f);
                    Probe(player + along * 32f);
                }
            GooSoundRules.PickMasses(Masses, Found, Players.Count);
            for (int i = 0; i < Masses.Length; i++)
            {
                // Just given: silent so far.
                if (!Masses[i].Used || Masses[i].Leaving || OwnSounds.Playing(MassChannels[i])) continue;
                MassFades[i] = 0f;
                MassPieces[i] = Pieces(new Vector3((float)Masses[i].X, (float)Masses[i].Y, (float)Masses[i].Z));
            }
        }

        // The goo near the ground (or roof) under a point round a player.
        private static void Probe(Vector3 at)
        {
            if (!Physics.Raycast(at + Vector3.up * 12f, Vector3.down, out var hit, 40f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                || !GooPool.GooNear(hit.point, 8f, out var spot)) return;
            double away = Away(spot, out int player);
            Found.Add(new BubbleSpot { X = spot.x, Y = spot.y, Z = spot.z, Away = away, Player = player });
        }

        private static float Away(Vector3 at, out int player)
        {
            float least = float.MaxValue;
            player = 0;
            for (int i = 0; i < Players.Count; i++)
            {
                float d = Vector3.Distance(Players[i], at);
                if (d < least) { least = d; player = i; }
            }
            return least;
        }

        private static bool HasGoo(Vector3 spot) => GooPool.GooNear(spot, 1.5f, out _);

        // How much goo is at a mass: the cover's pieces (5 at most are counted); a puddle counts as 3.
        private static int Pieces(Vector3 at) =>
            Math.Min(5, Math.Max(0, GooPool.CoverPatches(at, 6f, Patches, 0.7f)) + (Puddles.Nearest(at, 6f) != null ? 3 : 0));

        /// <summary>For the self-test: the sources playing within their reach of a player; <paramref name="dry"/> of them
        /// are on no goo.</summary>
        internal static int MassesHeard(out int dry)
        {
            int heard = 0;
            dry = 0;
            for (int i = 0; i < Masses.Length; i++)
            {
                if (!Masses[i].Used || Masses[i].Leaving || !OwnSounds.Playing(MassChannels[i])) continue;
                var at = new Vector3((float)Masses[i].X, (float)Masses[i].Y, (float)Masses[i].Z);
                if (Away(at, out _) > GooSoundRules.MassFar) continue;
                heard++;
                if (!HasGoo(at)) dry++;
            }
            return heard;
        }

        /// <summary>For the self-test: the sources playing at all.</summary>
        internal static int MassesPlaying() => MassChannels.Count(OwnSounds.Playing);

        // Each blob's whistle is timed to end as it lands.
        private static void Whistle(IReadOnlyList<Flying> flying, double age, uint seed)
        {
            List<(float Away, Flying One, GooShotSpec Spec, float Pitch)> due = null;
            for (int i = 0; i < flying.Count; i++)
            {
                var one = flying[i];
                if (one.Whistled || one.Kind == Landing.Picture) continue;
                var spec = GooSoundRules.Fall(SizeOf(one.Blob));
                var rng = new Rng(seed ^ 0x51f7u ^ unchecked((uint)(one.Blob.Index + 1) * 2654435761u));
                float pitch = (float)rng.Range(spec.LeastPitch, spec.MostPitch);
                if (one.Flight - (age - one.Launched) > GooSoundRules.FallLength / pitch) continue;
                one.Whistled = true;
                float away = GooView.CameraDistance(one.To);
                if (away > GooSoundRules.FallReach) continue;
                (due ?? (due = new List<(float, Flying, GooShotSpec, float)>())).Add((away, one, spec, pitch));
            }
            if (due == null) return;
            foreach (var (_, one, spec, pitch) in due.OrderBy(d => d.Away))
            {
                if (Caps.FallsFull(Time.time)) break;
                if (Shot(spec, one.To, pitch: pitch)) Caps.Fell(Time.time + GooSoundRules.FallLength / pitch);
            }
        }

        private static void Roll(float seconds)
        {
            _fade = Mathf.MoveTowards(_fade, _rumbling ? 1f : 0f, seconds / (_rumbling ? GooSoundRules.RumbleIn : GooSoundRules.RumbleOut));
            if (_fade <= 0f)
            {
                OwnSounds.Stop(ref _rumble);
                return;
            }
            var at = new Vector3((float)GooPlan.PlantX, (float)GooPlan.Chimneys[0].Y, (float)GooPlan.PlantZ);
            float away = GooView.CameraDistance(at);
            bool was = OwnSounds.Playing(_rumble);
            OwnSounds.Set(ref _rumble, OwnSounds.GooRumble, false, at, (float)(GooSoundRules.Rumble(away) * _fade * Tuning.GooSound), 1f,
                          GooSoundRules.RumbleSpread);
            if (!was && OwnSounds.Playing(_rumble)) _rumbles++;
        }

        // The nearest big enough puddles on the ground bubble.
        private static void Bubble()
        {
            if (Puddles.Count == 0)
            {
                bool any = false;
                for (int i = 0; i < Bubbling.Length; i++) any |= Bubbling[i] != 0;
                if (!any) return;
            }
            Near.Clear();
            var puddles = Puddles.List;
            for (int k = 0; k < puddles.Count; k++)
            {
                var p = puddles[k];
                if (!Puddles.Loaded(p) || p.Place.Normal.y < 0.5f || p.Body < GooSoundRules.BubbleLeast) continue;
                float away = GooView.CameraDistance(p.Place.Point);
                if (away < GooSoundRules.BubbleReach) Near.Add((away, p));
            }
            Near.Sort((a, b) => a.Away.CompareTo(b.Away));
            if (Near.Count > Bubbles.Length) Near.RemoveRange(Bubbles.Length, Near.Count - Bubbles.Length);
            // A puddle keeps its channel while it is among them.
            for (int i = 0; i < Bubbles.Length; i++)
            {
                bool kept = false;
                for (int k = 0; k < Near.Count; k++) kept |= Near[k].Puddle.Id == Bubbling[i];
                if (kept) continue;
                OwnSounds.Stop(ref Bubbles[i]);
                Bubbling[i] = 0;
            }
            foreach (var (away, p) in Near)
            {
                int i = Array.IndexOf(Bubbling, p.Id);
                if (i < 0) i = Array.IndexOf(Bubbling, 0);
                Bubbling[i] = p.Id;
                bool was = OwnSounds.Playing(Bubbles[i]);
                OwnSounds.Set(ref Bubbles[i], OwnSounds.Bubble, false, p.Place.Point,
                              (float)(GooSoundRules.Bubble(away, p.Amount) * Tuning.GooSound), GooSoundRules.BubblePitch(p.Id),
                              GooSoundRules.BubbleSpread);
                if (!was && OwnSounds.Playing(Bubbles[i])) _bubbles++;
            }
        }

        // ------------------------------------------------------------------ one-shots

        private static bool Shot(GooShotSpec spec, Vector3 at, float? level = null, float? pitch = null, bool dull = false,
                                 int? file = null)
        {
            if (!Usable || GooEvent.Hushed || !GooSoundRules.Reaches(GooView.CameraDistance(at), spec.Far)) return false;
            if (!Caps.Take(spec.First, Time.time)) return false;
            int sound = file ?? GooSoundRules.Pick(spec.First, spec.Count, ref Last[spec.First], UnityEngine.Random.value);
            float high = pitch ?? UnityEngine.Random.Range(spec.LeastPitch, spec.MostPitch);
            OwnSounds.Play(sound, at, (float)((level ?? spec.Level) * Tuning.GooSound), high, spec.Near, spec.Far, dull);
            Played[sound]++;
            Ending.RemoveAll(end => end <= Time.time);
            Ending.Add(Time.time + OwnSounds.Seconds(sound) / high);
            _most = Math.Max(_most, Ending.Count);
            return true;
        }

        private static void Try(Action play)
        {
            if (_broken) return;
            try { play(); }
            catch (Exception e) { Broke(e); }
        }

        private static void Broke(Exception e)
        {
            _broken = true;
            Plugin.Write.LogWarning("the goo leak goes on without its own sounds: " + e);
            Clear();
        }

        /// <summary>The loops stop; what plays once ends by itself.</summary>
        internal static void Clear()
        {
            Waiting.Clear();
            _rumbling = false;
            _fade = 0f;
            try
            {
                OwnSounds.Stop(ref _rumble);
                for (int i = 0; i < Bubbles.Length; i++)
                {
                    OwnSounds.Stop(ref Bubbles[i]);
                    Bubbling[i] = 0;
                }
                for (int i = 0; i < Masses.Length; i++)
                {
                    OwnSounds.Stop(ref MassChannels[i]);
                    Masses[i] = default;
                    MassFades[i] = 0f;
                }
            }
            catch (Exception e) { Plugin.Write.LogWarning("the goo's loops don't stop: " + e.Message); }
        }

        // ------------------------------------------------------------------ for the self-test

        internal static void ResetCounts()
        {
            Array.Clear(Played, 0, Played.Length);
            _most = _rumbles = _bubbles = _masses = Fallbacks = 0;
        }

        /// <summary>How often each group played since the last reset.</summary>
        internal static string Report()
        {
            var groups = Enumerable.Range(0, Played.Length).Where(i => Played[i] > 0)
                .GroupBy(i => Group(OwnSounds.Files[i])).Select(g => $"{g.Key} {g.Sum(i => Played[i])}");
            return $"{(OwnSounds.Ready ? OwnSounds.Files.Length : 0)} files, one-shots: {string.Join(", ", groups.DefaultIfEmpty("none"))}; " +
                   $"{_most} at once at most; loop starts: rumble {_rumbles}, bubble {_bubbles}, masses {_masses}; game events {Fallbacks}{(_broken ? "; BROKEN" : "")}";
        }

        private static string Group(string file)
        {
            var name = file.Substring(0, file.Length - ".ogg".Length);
            return name.Length > 2 && name[name.Length - 2] == '-' ? name.Substring(0, name.Length - 2) : name;
        }
    }
}
