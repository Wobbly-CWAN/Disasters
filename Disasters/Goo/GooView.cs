using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FMOD.Studio;
using FMODUnity;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Disasters.Goo
{
    /// <summary>All of a goo leak that is seen or heard once: smoke, coughs, spray, blobs and their tails, rings, slicks and
    /// splats. Each part fails alone. When the leak ends by itself, what is left stays here until it has gone.</summary>
    internal static class GooView
    {
        private const string BurstGuid = "99526f99dc69b5c4b95bf92b67846ebe", BigGuid = "c85a0014fc68f86448dabebe5cafe7d7",
            SplashGuid = "250e723afd375f94db16b43ff2b13ee6";
        private const string SplatSound = "event:/Impacts/Impacts_PieSplat";
        private const int MostBlobs = 40, MostRings = 8, MostSlicks = 24, MostSplats = 16, MostStayed = 96, TailPuffs = 40;
        private const float Gravity = 19.62f, SlickLife = 40f, SplatLife = 60f, SplatGoes = 15f, PopTime = 1f, Flung = 1f;
        private static readonly Color Green = new Color(0.25f, 0.95f, 0.15f), TailGreen = new Color(0.10f, 0.80f, 0.05f),
            HaloGreen = new Color(0.55f, 1f, 0.35f);

        private sealed class Blob
        {
            internal GameObject Object;
        }

        private sealed class Slicked
        {
            internal GameObject Object;
            internal Renderer Renderer;
            internal Vector3 At;
            internal float Born;
        }

        private sealed class Splatted
        {
            internal GameObject Object;
            internal Mesh Mesh;
            internal Transform On;
            /// <summary>Its place, way up and way down the wall, in the parent's frame when there is one; the parent's scale.</summary>
            internal Vector3 At, Up, Down, Shrink;
            internal float Born, Radius;
            internal float? Held;
            internal bool Wall, Used;
        }

        /// <summary>Puffs thrown from a place: a burst at a chimney's mouth, a splat far from the game's bursts.</summary>
        private struct Throw
        {
            internal Vector3 At;
            internal float Born;
            internal uint Seed;
            internal bool Few;
        }

        private static GooPlan _plan;
        private static double _age, _stoppedAt;
        private static bool _released, _popDry;
        private static float _popped = -1f;

        private static GameObject _holder;
        private static Material _flare, _wet, _strong, _clear;
        // The game's, kept: looking through every loaded material takes a while.
        private static Material _standard;
        private static Texture2D _shade;
        private static Mesh _ball, _ring, _disc;
        private static readonly Blob[] Blobs = new Blob[MostBlobs];
        private static readonly GameObject[] Rings = new GameObject[MostRings];
        private static readonly Slicked[] Slicks = new Slicked[MostSlicks];
        private static readonly Splatted[] Splats = new Splatted[MostSplats];
        private static readonly Queue<SplatPlace> Waiting = new Queue<SplatPlace>();
        private static readonly Mesh[] StainShapes = new Mesh[8], WallShapes = new Mesh[4];
        private const int MostSides = 100;
        private const float SideGap = 0.2f;
        // Down-ray stains, side-ray stains, side rays tried.
        private static int _sides, _tried;
        private static double _nextSide;
        private static bool _stainsTold;
        /// <summary>The puddles' objects, under their own root: they outlive a new leak's start.</summary>
        private static readonly Splatted[] Stayed = new Splatted[MostStayed];
        private static readonly bool[] Taken = new bool[MostStayed];
        private static readonly Queue<(int Slot, SplatPlace Place)> Staying = new Queue<(int, SplatPlace)>();
        private static GameObject _stays;
        private static readonly List<Throw> Thrown = new List<Throw>();
        private static readonly List<float> BurstTimes = new List<float>();
        private static int _coughed, _bursting;
        private static Puffs _tails, _drops;

        // The first call of each maker and drawer has a frame of its own after Begin (all in one, the summon's frame took
        // 36 ms). Frame 0 is the alarm's. Nothing of these shows before the first sputter.
        private const int PuffsFrame = 1, SmokersFrame = 2, ClogFrame = 3, SmokeFrame = 9, BlobsFrame = 10, SplatsFrame = 11,
            SoundsFrame = 12, CoverFrame = 13, EruptFrame = 14;
        // Drawn frames since Begin.
        private static int _warm;
        // Goo of the last leak still lies at Begin: its splats are placed from the first frame.
        private static bool _old;
        internal static bool SoundsDue => _warm >= SoundsFrame;
        internal static bool CoverDue => _warm >= CoverFrame;
        private static readonly List<(ParticleSystem System, ParticleSystem.MinMaxGradient Colour)> Stacks =
            new List<(ParticleSystem, ParticleSystem.MinMaxGradient)>();
        private static float _nextStacks;
        private static readonly List<ParticleSystem> Smokers = new List<ParticleSystem>();

        private static LookAssets.Request[] _requests;
        private static readonly BaseParticle[] Prefabs = new BaseParticle[3];
        private static readonly bool[] Asked = new bool[3];

        private static readonly Dictionary<string, bool> Known = new Dictionary<string, bool>();
        private static bool _blobsBroken, _ringsBroken, _slicksBroken, _splatsBroken, _soundBroken, _stacksBroken,
            _burstsBroken, _puffsBroken, _stainsBroken;

        // For the self-test.
        internal static int MostShown { get; private set; }
        internal static int BurstsPlayed { get; private set; }
        internal static int SplatsBuilt { get; private set; }
        /// <summary>The next splats keep this amount and never fade: for the self-test's pictures.</summary>
        internal static float? Hold;
        /// <summary>Which of the two looks the next splats get: 0 the plan's, 1 a darker green that glows as much. For the owner to pick.</summary>
        internal static int Look;
        /// <summary>The last splat built: its mesh's size and what building it took.</summary>
        internal static int LastVertices { get; private set; }
        internal static double LastBuildMs { get; private set; }

        internal static int SplatsLying
        {
            get
            {
                int n = 0;
                foreach (var one in Splats) if (one != null && one.Used && one.Object) n++;
                return n;
            }
        }

        internal static int SlicksLying
        {
            get
            {
                int n = 0;
                foreach (var one in Slicks) if (one != null && one.Object && one.Object.activeSelf) n++;
                return n;
            }
        }

        internal static string Fallbacks =>
            $"prefabs {(Prefabs[0] ? 1 : 0)}{(Prefabs[1] ? 1 : 0)}{(Prefabs[2] ? 1 : 0)}, lit {(_wet && _wet.shader.name == "Standard")}, " +
            $"game smoke {Stacks.Count}, broken:{(_blobsBroken ? " blobs" : "")}{(_ringsBroken ? " rings" : "")}" +
            $"{(_slicksBroken ? " slicks" : "")}{(_splatsBroken ? " splats" : "")}{(_stainsBroken ? " stains" : "")}{(_soundBroken ? " sound" : "")}" +
            $"{(_stacksBroken ? " stacks" : "")}{(_burstsBroken ? " bursts" : "")}{(_puffsBroken ? " puffs" : "")}; {GooClog.Debug()}; {GooErupt.Debug()}";

        // ------------------------------------------------------------------ loading

        /// <summary>The three toxic prefabs, once. Without one, puffs stand in.</summary>
        internal static void Preload()
        {
            if (_burstsBroken || !Settings.ActiveHere) return;
            try
            {
                if (_requests == null)
                    _requests = new[] { new LookAssets.Request(BurstGuid), new LookAssets.Request(BigGuid), new LookAssets.Request(SplashGuid) };
                for (int i = 0; i < 3; i++)
                {
                    if (Asked[i] || !_requests[i].Done) continue;
                    Asked[i] = true;
                    Prefabs[i] = _requests[i].Result ? _requests[i].Result.GetComponent<BaseParticle>() : null;
                    if (!Prefabs[i]) Plugin.Write.LogWarning("a goo burst didn't load, puffs stand in: " + _requests[i].Error);
                }
            }
            catch (Exception e) { _burstsBroken = Broke("bursts", e); }
        }

        // ------------------------------------------------------------------ making

        internal static void Begin(GooPlan plan)
        {
            _old = Puddles.Count > 0;
            End(_old);
            _warm = 0;
            _plan = plan;
            _age = 0;
            _stoppedAt = double.PositiveInfinity;
            _blobsBroken = _ringsBroken = _slicksBroken = _splatsBroken = _soundBroken = _stacksBroken = _puffsBroken = _stainsBroken = false;
            MostShown = BurstsPlayed = SplatsBuilt = 0;
            _holder = new GameObject("Disasters goo");
            GooSounds.Begin();
            if (!Sirens.Wanted) Plugin.Write.LogInfo("goo alarm: off (air raid sirens are switched off in this world or fine-tuned to 0)");
            GooClog.Begin(_holder.transform);
            GooRuns.Begin(_holder.transform);
            GooErupt.Begin(_holder.transform);
            Materials();
            _ball = Ball();
            _ring = Flat(24, 0.85f);
            _disc = Flat(16, 0f);
            for (int i = 0; i < MostBlobs; i++) Blobs[i] = new Blob { Object = Thing("blob", _ball, _flare) };
            for (int i = 0; i < MostRings; i++) Rings[i] = Thing("ring", _ring, _flare);
            for (int i = 0; i < MostSlicks; i++)
            {
                var o = Thing("slick", _disc, _clear);
                Slicks[i] = new Slicked { Object = o, Renderer = o.GetComponent<MeshRenderer>() };
            }
            for (int i = 0; i < MostSplats; i++)
                Splats[i] = new Splatted { Mesh = new Mesh { name = "Disasters splat", hideFlags = HideFlags.DontUnloadUnusedAsset } };
            if (!_stays) _stays = new GameObject("Disasters goo stays");
        }

        internal static GameObject Thing(string name, Mesh mesh, Material material, Transform under = null)
        {
            var o = new GameObject("Disasters goo " + name);
            o.transform.SetParent(under ? under : _holder.transform, false);
            o.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = o.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            o.SetActive(false);
            return o;
        }

        // Two copies of a loaded Standard material with emission, so that variant of the shader is there.
        private static void Materials()
        {
            if (!_standard)
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                    if (m && m.shader && m.shader.name == "Standard" && m.IsKeywordEnabled("_EMISSION"))
                    {
                        _standard = m;
                        break;
                    }
            var found = _standard;
            if (found)
            {
                _flare = Copy(found, new Color(0f, 1f, 0.05f), new Color(0f, 2f, 0.1f));
                if (!_wet)
                {
                    _shade = NewRamp();
                    Ramp(_shade, 0.36f, 1f);
                    _wet = Wet(found, new Color(0.04f, 0.35f, 0.04f), WetGlow);
                    _strong = Wet(found, new Color(0.05f, 0.55f, 0.05f), new Color(0.04f, 1.2f, 0.08f));
                }
            }
            else
            {
                Plugin.Write.LogWarning("no lit goo: no Standard material with emission is loaded");
                _flare = Plain();
                if (!_wet) _wet = Plain();
                if (!_strong) _strong = Plain();
            }
            // A slick fades, which an opaque material can't.
            _clear = Plain();
            _clear.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            _clear.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            _clear.SetInt("_ZWrite", 0);
            _clear.SetInt("_Cull", (int)CullMode.Off);
            _clear.renderQueue = 3000;
        }

        private static Material Wet(Material from, Color colour, Color glow)
        {
            var material = Copy(from, colour, glow);
            material.SetFloat("_Glossiness", 0.9f);
            material.SetFloat("_Metallic", 0f);
            material.SetTexture("_MainTex", _shade);
            // The pattern glows too, or the glow washes it out.
            material.SetTexture("_EmissionMap", _shade);
            return material;
        }

        /// <summary>The wet goo's emission.</summary>
        internal static readonly Color WetGlow = new Color(0.12f, 1f, 0.05f);

        private const int RampWide = 64;

        internal static Texture2D NewRamp() => new Texture2D(RampWide, 1, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.DontUnloadUnusedAsset, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
        };

        // Along u, from a splat's middle to its rim: a dark rich middle, a bright rim and drops, a thin dark edge at the ground.
        internal static void Ramp(Texture2D texture, float body, float rim)
        {
            float[] at = { 0f, 0.55f, 0.8f, 0.93f, 0.97f, 1f }, share = { body, body + (rim - body) * 0.22f, rim, rim, 0.15f, 0.15f };
            var pixels = new Color32[RampWide];
            for (int i = 0, k = 0; i < RampWide; i++)
            {
                float u = i / (RampWide - 1f);
                while (k < at.Length - 2 && u > at[k + 1]) k++;
                byte grey = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(Mathf.Lerp(share[k], share[k + 1], (u - at[k]) / (at[k + 1] - at[k]))));
                pixels[i] = new Color32(grey, grey, grey, 255);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        private static Material Copy(Material from, Color colour, Color glow)
        {
            var material = new Material(from) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            foreach (var map in new[] { "_MainTex", "_EmissionMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_ParallaxMap",
                                        "_DetailMask", "_DetailAlbedoMap" })
                if (material.HasProperty(map)) material.SetTexture(map, null);
            material.SetColor("_Color", colour);
            material.SetColor("_EmissionColor", glow);
            return material;
        }

        private static Material Plain() =>
            new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.DontUnloadUnusedAsset, color = new Color(0f, 1f, 0.05f) };

        // An icosahedron split once: 42 points, radius a half.
        private static Mesh Ball()
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var points = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            int[] faces =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var halves = new Dictionary<int, int>();
            int Between(int a, int b)
            {
                int key = Math.Min(a, b) * 100 + Math.Max(a, b);
                if (halves.TryGetValue(key, out var found)) return found;
                points.Add((points[a].normalized + points[b].normalized) / 2f);
                return halves[key] = points.Count - 1;
            }
            var triangles = new List<int>();
            for (int i = 0; i < faces.Length; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2], ab = Between(a, b), bc = Between(b, c), ca = Between(c, a);
                triangles.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            var round = new Vector3[points.Count];
            for (int i = 0; i < round.Length; i++) round[i] = points[i].normalized * 0.5f;
            var mesh = new Mesh { name = "Disasters goo ball", hideFlags = HideFlags.DontUnloadUnusedAsset };
            mesh.vertices = round;
            mesh.triangles = triangles.ToArray();
            mesh.RecalculateNormals();
            return mesh;
        }

        // A flat ring from this share of its radius to all of it (0: a disc), seen from above, radius 1.
        private static Mesh Flat(int sides, float inner)
        {
            var points = new Vector3[sides * 2];
            var triangles = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a = i * 2f * Mathf.PI / sides;
                var way = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                points[i] = way;
                points[sides + i] = way * inner;
                int next = (i + 1) % sides;
                // Clockwise from above: it faces up.
                triangles.AddRange(new[] { i, sides + i, sides + next, i, sides + next, next });
            }
            var mesh = new Mesh { name = "Disasters goo ring", hideFlags = HideFlags.DontUnloadUnusedAsset };
            mesh.vertices = points;
            mesh.triangles = triangles.ToArray();
            mesh.RecalculateNormals();
            return mesh;
        }

        // ------------------------------------------------------------------ what the leak tells it

        internal static void Burst(int chimney, int blobs)
        {
            if (!_holder) return;
            // The leak's first is the blow.
            if (_bursting++ == 0) GooSounds.Cue(GooCue.Blow, new Vector3((float)GooPlan.PlantX, 146f, (float)GooPlan.PlantZ), 1f);
            else GooSounds.Cue(GooCue.Burst, Mouth(chimney), blobs / 5f);
        }

        /// <summary>The burst or splash where a blob comes down.</summary>
        internal static void Landed(Flying one)
        {
            if (!_holder || one.Kind == Landing.Picture) return;
            bool own = GooSounds.Landed(one);
            float away = CameraDistance(one.To);
            BurstTimes.RemoveAll(t => Time.time - t > 5f);
            bool water = one.Kind == Landing.Water;
            int which = water ? 2 : one.Blob.Deep ? 1 : 0;
            if (away <= 80f && Prefabs[which] && !_burstsBroken && (water || BurstTimes.Count < 3))
            {
                try
                {
                    Play(Prefabs[which], one.To, which == 1 ? 2f : 1.5f);
                    if (!water) BurstTimes.Add(Time.time);
                    BurstsPlayed++;
                    return;
                }
                catch (Exception e) { _burstsBroken = Broke("bursts", e); }
            }
            if (away > 300f) return;
            Thrown.Add(new Throw { At = one.To, Born = Time.time, Seed = _plan.Seed ^ unchecked((uint)(one.Blob.Index + 1) * 31u) });
            if (own) return;
            GooSounds.Fallbacks++;
            Sound(SplatSound, one.To, 0.8f, 1f);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Play(BaseParticle prefab, Vector3 at, float scale) =>
            UnitySingleton<ParticleManager>.Instance.PopPlayPush(prefab, at, Quaternion.identity, scale);

        internal static bool Slick(Vector3 at, GooBlob blob) => Slick(at, Mathf.Clamp((float)blob.Size + 0.5f, 3f, 5f) / 2f);

        /// <summary>New slicks a second that falling drops may ask for.</summary>
        private const int SlicksASecond = 2;
        private const float SlickNear = 8f;
        private static float _slickSecond;
        private static int _slicksAsked;

        /// <summary>A falling thing may end on the water here: in a slick that is near, which the place is then moved into, or
        /// in a new one of its own. Near is <paramref name="within"/> metres.</summary>
        internal static bool SlickRoom(ref float x, ref float z, float within = SlickNear)
        {
            if (!_holder || _slicksBroken) return false;
            foreach (var one in Slicks)
            {
                // One that will still be there when the thing is.
                if (one == null || !one.Object.activeSelf || Time.time - one.Born > SlickLife * 0.6f) continue;
                float dx = one.At.x - x, dz = one.At.z - z, away = Mathf.Sqrt(dx * dx + dz * dz);
                if (away > within) continue;
                float r = one.Object.transform.localScale.x * 0.6f;
                if (away > r)
                {
                    x = one.At.x - dx * r / away;
                    z = one.At.z - dz * r / away;
                }
                return true;
            }
            if (Time.time - _slickSecond >= 1f)
            {
                _slickSecond = Time.time;
                _slicksAsked = 0;
            }
            return ++_slicksAsked <= SlicksASecond;
        }

        /// <summary>A falling thing came down on the water: the slick it is in lasts on, or a new one of this radius.</summary>
        internal static bool Splashed(Vector3 at, float radius)
        {
            if (!_holder || _slicksBroken) return false;
            foreach (var one in Slicks)
            {
                if (one == null || !one.Object.activeSelf) continue;
                float dx = one.At.x - at.x, dz = one.At.z - at.z, r = one.Object.transform.localScale.x;
                if (dx * dx + dz * dz > r * r) continue;
                one.Born = Time.time;
                return true;
            }
            return Slick(at, radius);
        }

        /// <summary>For the self-test: where a slick lies.</summary>
        internal static bool SlickLying(out Vector3 at)
        {
            foreach (var one in Slicks)
                if (one != null && one.Object && one.Object.activeSelf)
                {
                    at = one.At;
                    return true;
                }
            at = default;
            return false;
        }

        private static bool Slick(Vector3 at, float radius)
        {
            if (!_holder || _slicksBroken) return false;
            try
            {
                var oldest = Slicks[0];
                foreach (var one in Slicks)
                {
                    if (!one.Object.activeSelf) { oldest = one; break; }
                    if (one.Born < oldest.Born) oldest = one;
                }
                oldest.At = at;
                oldest.Born = Time.time;
                oldest.Object.transform.localScale = new Vector3(radius, 1f, radius);
                oldest.Object.SetActive(true);
                return true;
            }
            catch (Exception e) { _slicksBroken = Broke("slicks", e); }
            return false;
        }

        /// <summary>One more splat, built in a frame of its own.</summary>
        internal static void Splat(SplatPlace place)
        {
            if (!_holder || _splatsBroken) return;
            // More than can lie: the oldest waiting one would only be replaced.
            if (Waiting.Count >= MostSplats) Waiting.Dequeue();
            Waiting.Enqueue(place);
        }

        /// <summary>For the log: the look-only marks (stains, and splats that are no puddle) this near.</summary>
        internal static int LooksNear(Vector3 at, float within)
        {
            if (!_holder) return 0;
            int n = 0;
            var root = _holder.transform;
            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                if (child.gameObject.activeSelf && child.name == "Disasters goo stain" && Vector3.Distance(child.position, at) <= within) n++;
            }
            foreach (var one in Splats)
                if (one != null && one.Used && one.Object && Vector3.Distance(one.Object.transform.position, at) <= within) n++;
            return n;
        }

        // One side ray at a time from the blow to the tail: splashes on walls and tower sides, where falling gobs never land.
        private static void Sides()
        {
            if (_stainsBroken || _plan.Bursts.Count == 0 || _age < _plan.Bursts[0].Time) return;
            if (_age >= Math.Min(_plan.Begins(GooPhase.Tail), _stoppedAt))
            {
                if (_stainsTold) return;
                _stainsTold = true;
                Plugin.Write.LogInfo($"goo stains: {_sides} of {_tried} side rays on walls and towers");
                return;
            }
            if (_tried >= EruptRules.SideRays || _sides >= MostSides || _age < _nextSide) return;
            _nextSide = _age + SideGap;
            try
            {
                EruptRules.Side(_plan.Seed, _tried++, out var from, out var way, out var reach, out var radius);
                if (!Physics.Raycast(Point(from), Point(way), out var hit, (float)reach, Ground.Solid, QueryTriggerInteraction.Ignore)
                    || Mathf.Abs(hit.normal.y) > 0.5f || !Splash(hit, (float)radius, true, _sides)) return;
                _sides++;
            }
            catch (Exception e) { _stainsBroken = Broke("stains", e); }
        }

        private static Vector3 Point(V3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);

        // A splat of a shared shape, smaller where the surface can't carry it, none on thin or broken things.
        private static bool Splash(RaycastHit hit, float radius, bool wall, int number)
        {
            var n = hit.normal;
            // A wall's shape runs down it: x is down along the surface.
            var x = Vector3.ProjectOnPlane(wall ? Vector3.down : Vector3.forward, n);
            if (x.sqrMagnitude < 0.01f) x = Vector3.ProjectOnPlane(Vector3.right, n);
            x.Normalize();
            var z = Vector3.Cross(x, n);
            if (!Lies(hit.point, n, x, z, radius) && !Lies(hit.point, n, x, z, radius *= 0.6f)) return false;
            var shapes = wall ? WallShapes : StainShapes;
            // Its shape, its turn and its stretch are its own, or a roof fills up with one star stamped in a row.
            var own = new Rng(_plan.Seed ^ (wall ? 0x61c3u : 0x1e4bu) ^ unchecked((uint)(number + 1) * 2654435761u));
            int shape = (int)(own.Next01() * shapes.Length);
            if (!shapes[shape])
            {
                shapes[shape] = new Mesh { name = "Disasters stain", hideFlags = HideFlags.DontUnloadUnusedAsset };
                Fill(shapes[shape], SplatShape.Build(SplatShape.Seed(_plan.Seed, (wall ? -101 : -1) - shape), wall));
            }
            var o = Thing("stain", shapes[shape], GooPool.GroundLook);
            o.transform.position = hit.point + n * (wall ? 0.05f : 0.02f);
            // On a wall only a little off level: its drips still hang.
            o.transform.rotation = wall ? Quaternion.AngleAxis((float)own.Range(-12, 12), n) * Quaternion.LookRotation(z, n)
                : Quaternion.FromToRotation(Vector3.up, n) * Quaternion.Euler(0f, (float)own.Range(0, 360), 0f);
            o.transform.localScale = new Vector3(radius * 1.15f * (float)own.Range(0.8, 1.2), (float)SplatShape.Height(radius),
                                                 radius * (float)own.Range(0.8, 1.2));
            o.SetActive(true);
            return true;
        }

        // The surface under four points of the rim stays close to the splat's plane.
        private static bool Lies(Vector3 at, Vector3 n, Vector3 x, Vector3 z, float radius)
        {
            for (int i = 0; i < 4; i++)
            {
                var rim = at + (i < 2 ? x : z) * ((i % 2 == 0 ? 0.8f : -0.8f) * radius);
                if (!Physics.Raycast(rim + n * 0.8f, -n, out var there, 1.6f, Ground.Solid, QueryTriggerInteraction.Ignore)
                    || Mathf.Abs(Vector3.Dot(there.point - at, n)) > 0.35f) return false;
            }
            return true;
        }

        /// <summary>A puddle's splat, which doesn't fade by itself. Its number for the calls below, -1 when none can be.</summary>
        internal static int Puddle(SplatPlace place)
        {
            if (!_holder || _splatsBroken) return -1;
            int slot = Array.IndexOf(Taken, false);
            if (slot < 0) return -1;
            Taken[slot] = true;
            if (Stayed[slot] == null)
                Stayed[slot] = new Splatted { Mesh = new Mesh { name = "Disasters splat", hideFlags = HideFlags.DontUnloadUnusedAsset } };
            Stayed[slot].Held = 1f;
            Stayed[slot].Used = false;
            Staying.Enqueue((slot, place));
            return slot;
        }

        internal static void Amount(int slot, float amount)
        {
            if (slot >= 0 && Taken[slot] && Stayed[slot] != null) Stayed[slot].Held = amount;
        }

        internal static void Show(int slot, bool on)
        {
            var one = slot >= 0 && Taken[slot] ? Stayed[slot] : null;
            if (one != null && one.Used && one.Object) one.Object.SetActive(on);
        }

        internal static void Free(int slot)
        {
            if (slot < 0 || !Taken[slot]) return;
            Taken[slot] = false;
            var one = Stayed[slot];
            if (one == null) return;
            if (one.Object) Object.Destroy(one.Object);
            one.Object = null;
            one.Used = false;
        }

        /// <summary>A few puffs where a puddle went.</summary>
        internal static void Few(Vector3 at)
        {
            if (_holder) Thrown.Add(new Throw { At = at, Born = Time.time, Seed = (uint)Thrown.Count + 31u, Few = true });
        }

        internal static bool Standing => _holder;
        /// <summary>The root of what outlives a new leak's start, or null.</summary>
        internal static GameObject Stays => _stays;
        /// <summary>The wet goo's material, or null.</summary>
        internal static Material WetLook => _wet;

        // One a frame, the puddles first.
        private static void Build()
        {
            if (_splatsBroken) return;
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                SplatPlace place = default;
                Splatted free = null;
                bool stays = false;
                float? held = Hold;
                while (Staying.Count > 0 && free == null)
                {
                    var next = Staying.Dequeue();
                    // Freed before it was built.
                    if (!Taken[next.Slot] || Stayed[next.Slot].Used) continue;
                    free = Stayed[next.Slot];
                    held = free.Held;
                    stays = true;
                    place = next.Place;
                }
                if (!stays)
                {
                    if (Waiting.Count == 0) return;
                    place = Waiting.Dequeue();
                    free = Splats[0];
                    foreach (var one in Splats)
                    {
                        if (!one.Used || !one.Object) { free = one; break; }
                        if (one.Born < free.Born) free = one;
                    }
                }
                bool wall = place.Normal.y < 0.5f;
                var shape = SplatShape.Build(place.Seed, wall);
                int vertices = Fill(free.Mesh, shape);
                if (free.Object) Object.Destroy(free.Object);
                free.Object = Thing("splat", free.Mesh, Look == 1 ? _strong : GooPool.GroundLook);
                if (stays) free.Object.transform.SetParent(_stays.transform, false);

                // x along its travel laid on the surface; on a wall straight down it.
                var x = Vector3.ProjectOnPlane(wall ? Vector3.down : place.Travel, place.Normal);
                if (x.sqrMagnitude < 0.01f) x = Vector3.ProjectOnPlane(Vector3.forward, place.Normal);
                x.Normalize();
                // Neighbours come from the same chimney: along their travel they would all point the same way.
                var own = new Rng(place.Seed ^ 0x4a19u);
                x = Quaternion.AngleAxis((float)(wall ? own.Range(-12, 12) : own.Range(0, 360)), place.Normal) * x;
                var stretch = new Vector3((float)own.Range(0.85, 1.15), 1f, (float)own.Range(0.85, 1.15));
                var turn = Quaternion.LookRotation(Vector3.Cross(x, place.Normal), place.Normal);
                var at = place.Point + place.Normal * 0.02f;
                free.Wall = wall;
                free.Radius = place.Radius;
                free.Born = Time.time;
                free.Held = held;
                free.Used = true;
                free.On = place.On ? place.On : null;
                if (free.On)
                {
                    free.At = free.On.InverseTransformPoint(at);
                    free.Up = free.On.InverseTransformVector(place.Normal);
                    free.Down = free.On.InverseTransformVector(x);
                    var s = free.On.lossyScale;
                    free.Shrink = Vector3.Scale(stretch, new Vector3(1f / Mathf.Max(0.01f, s.x), 1f / Mathf.Max(0.01f, s.y), 1f / Mathf.Max(0.01f, s.z)));
                    var local = Quaternion.Inverse(free.On.rotation) * turn;
                    free.Object.transform.SetParent(free.On, false);
                    free.Object.transform.localRotation = local;
                }
                else
                {
                    free.At = at;
                    free.Up = place.Normal;
                    free.Down = x;
                    free.Shrink = stretch;
                    free.Object.transform.rotation = turn;
                }
                Place(free);
                if (free.Object) free.Object.SetActive(true);
                SplatsBuilt++;
                LastVertices = vertices;
                LastBuildMs = clock.Elapsed.TotalMilliseconds;
            }
            catch (Exception e) { _splatsBroken = Broke("splats", e); }
        }

        // The shape into the mesh; how many vertices it has.
        private static int Fill(Mesh mesh, SplatShape shape)
        {
            var points = new Vector3[shape.Vertices.Count];
            var uv = new Vector2[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var v = shape.Vertices[i];
                points[i] = new Vector3((float)v.X, (float)v.Y, (float)v.Z);
                uv[i] = new Vector2((float)shape.Uv[i].X, 0f);
            }
            mesh.Clear();
            mesh.vertices = points;
            mesh.uv = uv;
            mesh.triangles = shape.Triangles.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return points.Length;
        }

        // Its size, depth and, on a wall, how far it has run, at its age.
        private static void Place(Splatted one)
        {
            float age = Time.time - one.Born;
            float amount = one.Held ?? Mathf.Clamp01((SplatLife - age) / SplatGoes);
            if (amount <= 0f)
            {
                Object.Destroy(one.Object);
                one.Object = null;
                one.Used = false;
                return;
            }
            float across = (float)SplatShape.Scale(amount) * one.Radius, height = (float)SplatShape.Height(one.Radius);
            var at = one.At - one.Up * ((float)SplatShape.Sink(amount) * height);
            if (one.Wall) at += one.Down * (0.3f * Mathf.Clamp01(age / 4f));
            var scale = Vector3.Scale(new Vector3(across * 1.15f, height * (float)SplatShape.Flat(amount), across), one.Shrink);
            var t = one.Object.transform;
            if (one.On) t.localPosition = at;
            else t.position = at;
            t.localScale = scale;
        }

        // ------------------------------------------------------------------ the frame

        /// <summary>While the leak runs.</summary>
        internal static void Frame(double age, double stoppedAt, List<Flying> flying)
        {
            if (!_holder) return;
            _age = age;
            _stoppedAt = stoppedAt;
            Draw(flying);
        }

        /// <summary>The leak has ended by itself: what is left goes on until it has gone.</summary>
        internal static void Release() => _released = true;

        /// <summary>The blobs shrink to nothing, and then all of it goes.</summary>
        internal static void PopAll()
        {
            if (!_holder) return;
            _popped = Time.time;
            _released = true;
            Waiting.Clear();
            Stop(_age);
        }

        /// <summary>The leak is shut off: the view may outlive the event, so it is told.</summary>
        internal static void Stop(double age) => _stoppedAt = Math.Min(_stoppedAt, age);

        private static readonly List<Flying> None = new List<Flying>();

        /// <summary>"Stop all" with puddles down: once they have sunk, the rest goes as <see cref="PopAll"/> has it.</summary>
        internal static void PopOnceDry() => _popDry = true;

        internal static void Linger()
        {
            if (!_holder || !_released) return;
            if (_popDry && Puddles.Count == 0)
            {
                _popDry = false;
                PopAll();
            }
            _age += Time.deltaTime;
            if (_popped >= 0f)
            {
                float left = 1f - (Time.time - _popped) / PopTime;
                if (left <= 0f || !Settings.ActiveHere) { End(); return; }
                foreach (var blob in Blobs) if (blob.Object.activeSelf) blob.Object.transform.localScale *= left;
                // What erupted shrinks away with them.
                GooClog.Frame(_plan, _age, _stoppedAt);
                GooRuns.Shrink(left);
                GooRuns.Frame(_plan, _age, _stoppedAt);
                GooErupt.Frame(_plan, _age, _stoppedAt);
                GooErupt.Flush();
                return;
            }
            Draw(None);
            if (Settings.ActiveHere && (Puddles.Count > 0 || SplatsLying > 0 || SlicksLying > 0 || Waiting.Count > 0 || Thrown.Count > 0
                                        || GooErupt.Alive > 0
                                        || _plan.Smoke(_age, _stoppedAt) > 0)) return;
            End();
        }

        private static void Draw(List<Flying> flying)
        {
            int warm = _warm;
            if (_warm < EruptFrame) _warm++;
            if (warm >= PuffsFrame) MakePuffs();
            GooSlow.Mark(GooSlow.Part.ViewPuffs);
            // The look for the chimneys' smoke systems goes through the whole scene.
            if (warm == SmokersFrame) GameSmoke();
            if (warm >= ClogFrame) GooClog.Frame(_plan, _age, _stoppedAt);
            GooSlow.Mark(GooSlow.Part.ViewClog);
            GooRuns.Frame(_plan, _age, _stoppedAt);
            GooSlow.Mark(GooSlow.Part.ViewRuns);
            if (warm >= SmokeFrame) Smoke();
            GooSlow.Mark(GooSlow.Part.ViewSmoke);
            if (warm >= EruptFrame) GooErupt.Frame(_plan, _age, _stoppedAt);
            GooSlow.Mark(GooSlow.Part.ViewErupt);
            if (warm >= BlobsFrame)
            {
                Coughs();
                Throws();
                DrawBlobs(flying);
                DrawRings(flying);
            }
            GooSlow.Mark(GooSlow.Part.ViewBlobs);
            if (warm >= SplatsFrame || _old)
            {
                DrawSlicks();
                DrawSplats();
                Build();
                Sides();
            }
            GooSlow.Mark(GooSlow.Part.ViewSplats);
            int shown = GooErupt.Flush();
            shown += Flushed(_tails);
            shown += Flushed(_drops);
            GooSlow.Mark(GooSlow.Part.ViewFlush);
            MostShown = Math.Max(MostShown, shown);
        }

        // How many it shows.
        private static int Flushed(Puffs puffs)
        {
            if (puffs == null || _puffsBroken) return 0;
            try
            {
                puffs.Flush();
                return puffs.Shown;
            }
            catch (Exception e) { _puffsBroken = Broke("puffs", e); }
            return 0;
        }

        private static void MakePuffs()
        {
            if (_tails != null || _puffsBroken || !LookAssets.Done) return;
            try
            {
                var look = LookAssets.Dust ?? LookAssets.Cloud;
                if (look == null) return;
                _tails = new Puffs(_holder.transform, "goo tails", look, MostBlobs * (TailPuffs + 1));
                _drops = new Puffs(_holder.transform, "goo drops", look, 300);
            }
            catch (Exception e) { _puffsBroken = Broke("puffs", e); }
        }

        // Where it stands now, on a swelling chimney.
        private static Vector3 Mouth(int chimney) => GooClog.Mouth(chimney);

        internal static Vector3 Wind => new Vector3((float)_plan.WindX, 0f, (float)_plan.WindZ);

        // The game's own smoke keeps its tint; the rest of the smoke is the eruption's.
        private static void Smoke()
        {
            if (_stacksBroken || Time.time < _nextStacks) return;
            _nextStacks = Time.time + 1f;
            try { TintStacks((float)_plan.Smoke(_age, _stoppedAt)); }
            catch (Exception e) { _stacksBroken = Broke("game smoke", e); }
        }

        /// <summary>The smoke systems on the plant's chimneys, looked for until some are found.</summary>
        internal static IReadOnlyList<ParticleSystem> GameSmoke()
        {
            if (Stacks.Count == 0) FindSmoke();
            return Smokers;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void FindSmoke()
        {
            Smokers.Clear();
            var plant = new Vector3((float)GooPlan.PlantX, 100f, (float)GooPlan.PlantZ);
            foreach (var system in Object.FindObjectsOfType<ParticleSystem>())
                if ((system.name == "Power Plant Smoke" || system.name == "Smoke02") && (system.transform.position - plant).magnitude < 200f)
                {
                    Stacks.Add((system, system.main.startColor));
                    Smokers.Add(system);
                }
        }

        // The game's own smoke takes a little of the colour.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void TintStacks(float share)
        {
            if (Stacks.Count == 0 && share > 0f) FindSmoke();
            foreach (var (system, colour) in Stacks)
                if (system) Colour(system, share > 0f ? new ParticleSystem.MinMaxGradient(Color.Lerp(colour.color, Green, share)) : colour);
        }

        // Game Pass strips setters the game never calls, so through reflection, as the puffs' sheet.
        private static void Colour(ParticleSystem system, ParticleSystem.MinMaxGradient colour)
        {
            object main = system.main;
            var property = main.GetType().GetProperty("startColor");
            if (property != null && property.CanWrite) property.SetValue(main, colour, null);
        }

        // A puff thrown from a place: where it is after so many seconds.
        private static Vector3 Arc(Vector3 from, Vector3 speed, float t) => from + speed * t + Vector3.down * (Gravity / 2f * t * t);

        private static void Coughs()
        {
            var coughs = _plan.Coughs;
            while (_coughed < coughs.Count && coughs[_coughed].Time <= Math.Min(_age, _stoppedAt))
            {
                var cough = coughs[_coughed++];
                // The choke before the blow gets no burp.
                if (cough.Last) continue;
                GooSounds.Cue(GooCue.Cough, Mouth(cough.Chimney), (float)cough.Strength);
            }
            if (_drops == null || _puffsBroken) return;
            float wind = (float)_plan.WindStrength;
            for (int n = 0; n < _coughed; n++)
            {
                var cough = coughs[n];
                float t = (float)(_age - cough.Time);
                if (cough.Last || t < 0f || t >= 3f) continue;
                var mouth = Mouth(cough.Chimney);
                float strength = (float)cough.Strength, size = (2f + 6f * strength) * Mathf.Clamp01(t), alpha = 0.8f * (1f - t / 3f);
                var rng = new Rng(_plan.Seed ^ unchecked((uint)(n + 1) * 2654435761u));
                for (int i = 0; i < 6; i++)
                {
                    var off = new Vector3((float)rng.Range(-0.3, 0.3), (float)rng.Range(0, 0.6), (float)rng.Range(-0.3, 0.3));
                    _drops.Add(mouth + off * size + Wind * (wind * t), size * 0.7f, alpha, Green, i * 61);
                }
                int drops = Mathf.RoundToInt(3f + 5f * strength);
                float up = Mathf.Sqrt(2f * Gravity * (5f + 20f * strength)), flight = 2f * up / Gravity;
                for (int i = 0; i < drops; i++)
                {
                    float a = (float)rng.Range(0, 2 * Math.PI), out_ = (float)rng.Range(2, 6) / flight;
                    if (t > flight) continue;
                    var speed = new Vector3(Mathf.Cos(a) * out_, up, Mathf.Sin(a) * out_) + Wind * (2f * wind);
                    _drops.Add(Arc(mouth, speed, t), 0.8f, 0.9f, Green, 0);
                }
            }
        }

        // 24 puffs flung out 4 m from a splat; 6 where a puddle went.
        private static void Throws()
        {
            for (int n = Thrown.Count - 1; n >= 0; n--)
            {
                var one = Thrown[n];
                float t = Time.time - one.Born;
                if (t >= Flung)
                {
                    Thrown.RemoveAt(n);
                    continue;
                }
                if (_drops == null || _puffsBroken) continue;
                var rng = new Rng(one.Seed);
                int count = one.Few ? 6 : 24;
                for (int i = 0; i < count; i++)
                {
                    float a = (float)rng.Range(0, 2 * Math.PI), much = (float)rng.Range(0.5, 1);
                    float up = Gravity * Flung / 2f * much, out_ = 4f * much / Flung;
                    var at = Arc(one.At, new Vector3(Mathf.Cos(a) * out_, up, Mathf.Sin(a) * out_), t);
                    _drops.Add(at, 0.6f, 0.9f * (1f - t / Flung), Green, i * 37);
                }
            }
        }

        private static readonly List<(float Away, Flying One, Vector3 At, float Width)> Near =
            new List<(float, Flying, Vector3, float)>();

        private static Vector3 Where(Flying one, double t)
        {
            var at = _plan.At(new V3(one.From.x, one.From.y, one.From.z), new V3(one.To.x, one.To.y, one.To.z), one.Flight, t, one.Loft, one.Side);
            return new Vector3((float)at.X, (float)at.Y, (float)at.Z);
        }

        private static void DrawBlobs(List<Flying> flying)
        {
            if (_blobsBroken) return;
            try
            {
                Near.Clear();
                foreach (var one in flying)
                {
                    var at = Where(one, _age - one.Launched);
                    float away = CameraDistance(at);
                    Near.Add((away, one, at, (float)GooPlan.DrawnSize(one.Blob.Size, away < float.MaxValue ? away : 0)));
                }
                Near.Sort((a, b) => a.Away.CompareTo(b.Away));
                for (int i = 0; i < MostBlobs; i++)
                {
                    var blob = Blobs[i].Object;
                    if (i >= Near.Count) { blob.SetActive(false); continue; }
                    var (_, one, at, width) = Near[i];
                    double t = _age - one.Launched;
                    var way = Where(one, t + 0.05) - at;
                    float wobble = 0.15f * Mathf.Sin((float)(t * 4 * Math.PI) + one.Blob.Index);
                    blob.transform.position = at;
                    if (way.sqrMagnitude > 1e-6f) blob.transform.rotation = Quaternion.LookRotation(way);
                    float across = width * 0.85f * (1f + wobble);
                    blob.transform.localScale = new Vector3(across, across, width * 1.4f * (1f - wobble));
                    blob.SetActive(true);
                }
                if (_tails == null || _puffsBroken) return;
                // The nearest first, so theirs are never the ones left out.
                foreach (var (_, one, _, width) in Near)
                {
                    double t = _age - one.Launched;
                    // A soft glow round the head.
                    _tails.Add(Where(one, t), width * 2.4f, 0.30f, HaloGreen, 0);
                    for (int k = 1; k <= TailPuffs; k++)
                    {
                        double then = t - EruptRules.TailBack(k);
                        if (then < 0) break;
                        float share = k / (float)TailPuffs;
                        var at = Where(one, then);
                        // Near the head never so small that the tail breaks into dots; further back it does, into beads.
                        // They fade by shrinking: at low alpha green over the sky turns pale.
                        float size = k <= 10
                            ? Mathf.Max(width * (1f - share * 2f / 3f) * (1f - 0.6f * share), 0.8f * (at - Where(one, then + 0.05)).magnitude)
                            : width * (float)EruptRules.TailWidth(k);
                        _tails.Add(at, size, 0.95f, TailGreen, k * 53);
                    }
                }
            }
            catch (Exception e)
            {
                _blobsBroken = Broke("blobs", e);
                foreach (var blob in Blobs) if (blob.Object) blob.Object.SetActive(false);
            }
        }

        private static void DrawRings(List<Flying> flying)
        {
            if (_ringsBroken) return;
            try
            {
                int used = 0;
                foreach (var one in flying)
                {
                    double left = one.Flight - (_age - one.Launched);
                    if (used >= MostRings || one.Kind != Landing.Ground || left > GooPlan.RingTime || left < 0
                        || CameraDistance(one.To) > 120f) continue;
                    var ring = Rings[used++];
                    float radius = Mathf.Lerp(1f, (float)GooPlan.KnockRadius, (float)(1 - left / GooPlan.RingTime));
                    if (left < 1) radius *= 1f + 0.12f * Mathf.Sin((float)(_age * 8 * Math.PI));
                    ring.transform.position = one.To + one.Normal * Over(one.To, one.Normal, radius);
                    ring.transform.rotation = Quaternion.FromToRotation(Vector3.up, one.Normal);
                    ring.transform.localScale = new Vector3(radius, 1f, radius);
                    ring.SetActive(true);
                }
                if (used < MostRings) used = LanderRingsFrom(used);
                MostRingsShown = Math.Max(MostRingsShown, used);
                for (int i = used; i < MostRings; i++) Rings[i].SetActive(false);
            }
            catch (Exception e)
            {
                _ringsBroken = Broke("rings", e);
                foreach (var ring in Rings) if (ring) ring.SetActive(false);
            }
        }

        private const float LanderNear = 25f;
        private static readonly Vector3[] RingPlayers = new Vector3[4], RingTo = new Vector3[MostRings];
        private static readonly float[] RingLeft = new float[MostRings];
        // For the self-test: ring frames drawn for landers, the most rings at once, and the first lander's ring.
        internal static int LanderRings, MostRingsShown;
        internal static Vector3 FirstLanderAt;
        internal static float FirstLanderLeft;

        // The things thrown from the chimneys that come down near a player get the rings the planned blobs leave (fix-6 F7).
        private static int LanderRingsFrom(int used)
        {
            var players = Net.LocalPlayers;
            int count = 0;
            for (int i = 0; i < players.Count && count < RingPlayers.Length; i++)
            {
                var at = players[i].Position;
                if (at.HasValue) RingPlayers[count++] = at.Value;
            }
            if (count == 0) return used;
            int n = GooErupt.Near(RingPlayers, count, LanderNear, (float)GooPlan.RingTime, RingTo, RingLeft, MostRings - used);
            for (int i = 0; i < n; i++)
            {
                var ring = Rings[used++];
                float radius = Mathf.Lerp(0.5f, 1.5f, 1f - RingLeft[i] / (float)GooPlan.RingTime);
                ring.transform.position = RingTo[i] + Vector3.up * Over(RingTo[i], Vector3.up, radius);
                ring.transform.rotation = Quaternion.identity;
                ring.transform.localScale = new Vector3(radius, 1f, radius);
                ring.SetActive(true);
                if (LanderRings++ == 0)
                {
                    FirstLanderAt = RingTo[i];
                    FirstLanderLeft = RingLeft[i];
                }
            }
            return used;
        }

        // The warning ring stays on top: over the cover's domes where goo already lies under it.
        private static float Over(Vector3 middle, Vector3 normal, float radius)
        {
            var side = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized * (radius * 0.92f);
            var other = Vector3.Cross(side, normal);
            return GooPool.CoverUnder(middle, 1f) != 0 || GooPool.CoverUnder(middle + side, 1f) != 0 || GooPool.CoverUnder(middle - side, 1f) != 0
                   || GooPool.CoverUnder(middle + other, 1f) != 0 || GooPool.CoverUnder(middle - other, 1f) != 0 ? 0.45f : 0.08f;
        }

        private static MaterialPropertyBlock _block;

        private static void DrawSlicks()
        {
            if (_slicksBroken) return;
            try
            {
                foreach (var one in Slicks)
                {
                    if (!one.Object.activeSelf) continue;
                    float alpha = 1f - (Time.time - one.Born) / SlickLife;
                    if (alpha <= 0f)
                    {
                        one.Object.SetActive(false);
                        continue;
                    }
                    double x = one.At.x, z = one.At.z;
                    float surface = Ground.Lake(x, z) ? one.At.y : (float)Weather.ModSea.Surface(x, z);
                    one.Object.transform.position = new Vector3(one.At.x, surface + 0.05f, one.At.z);
                    if (_block == null) _block = new MaterialPropertyBlock();
                    _block.SetColor("_Color", new Color(0.1f, 1f, 0.1f, alpha));
                    one.Renderer.SetPropertyBlock(_block);
                }
            }
            catch (Exception e)
            {
                _slicksBroken = Broke("slicks", e);
                foreach (var one in Slicks) if (one.Object) one.Object.SetActive(false);
            }
        }

        private static void DrawSplats()
        {
            if (_splatsBroken) return;
            try
            {
                foreach (var one in Stayed)
                    if (one != null && one.Used && one.Object && one.Object.activeSelf) Place(one);
                foreach (var one in Splats)
                {
                    if (!one.Used) continue;
                    // Gone with what it stuck to.
                    if (!one.Object) one.Used = false;
                    else Place(one);
                }
            }
            catch (Exception e)
            {
                _splatsBroken = Broke("splats", e);
                foreach (var one in Splats) if (one.Object) one.Object.SetActive(false);
            }
        }

        // ------------------------------------------------------------------ sound, as Bangs plays its own

        internal static float CameraDistance(Vector3 at)
        {
            float least = float.MaxValue;
            var cameras = ModCameras.All;
            for (int i = 0; i < cameras.Count; i++)
                if (cameras[i].IsValid && cameras[i].Camera.isActiveAndEnabled) least = Mathf.Min(least, Vector3.Distance(cameras[i].Camera.transform.position, at));
            return least;
        }

        // Older builds may lack one: it is left out.
        private static bool Usable(string path)
        {
            if (Known.TryGetValue(path, out bool ok)) return ok;
            try
            {
                var description = RuntimeManager.GetEventDescription(path);
                ok = description.isValid() && description.isOneshot(out bool oneShot) == FMOD.RESULT.OK && oneShot;
            }
            catch (Exception) { ok = false; }
            if (!ok) Plugin.Write.LogInfo("no " + path + " in this game: the goo goes without it");
            return Known[path] = ok;
        }

        private static void Sound(string path, Vector3 at, float volume, float pitch)
        {
            if (_soundBroken) return;
            try
            {
                if (!Usable(path)) return;
                var instance = RuntimeManager.CreateInstance(path);
                instance.setProperty(EVENT_PROPERTY.MINIMUM_DISTANCE, 40f);
                instance.setProperty(EVENT_PROPERTY.MAXIMUM_DISTANCE, 1500f);
                instance.set3DAttributes(RuntimeUtils.To3DAttributes(at));
                instance.setVolume(Mathf.Min(2f, volume));
                instance.setPitch(pitch);
                instance.start();
                instance.release();
            }
            catch (Exception e) { _soundBroken = Broke("sounds", e); }
        }

        private static bool Broke(string what, Exception e)
        {
            Plugin.Write.LogWarning($"the goo leak goes on without its {what}: {e}");
            return true;
        }

        // ------------------------------------------------------------------ the end

        internal static void End() => End(false);

        // With puddles still sinking, their objects and materials stay.
        private static void End(bool keep)
        {
            GooClog.End();
            GooRuns.End();
            GooErupt.End();
            GooSounds.Rumble(0f);
            _released = false;
            _popDry = false;
            _popped = -1f;
            Hold = null;
            Waiting.Clear();
            Thrown.Clear();
            BurstTimes.Clear();
            _coughed = _bursting = 0;
            _nextStacks = 0f;
            try
            {
                foreach (var (system, colour) in Stacks)
                    if (system) Colour(system, colour);
            }
            catch (Exception e) { Plugin.Write.LogWarning("the plant's smoke keeps its green: " + e.Message); }
            Stacks.Clear();
            Smokers.Clear();
            for (int i = 0; i < MostSplats; i++)
            {
                var one = Splats[i];
                if (one == null) continue;
                // A parented one isn't under the holder.
                if (one.Object) Object.Destroy(one.Object);
                if (one.Mesh) Object.Destroy(one.Mesh);
                Splats[i] = null;
            }
            // Their objects go with the holder.
            for (int i = 0; i < StainShapes.Length; i++)
            {
                if (StainShapes[i]) Object.Destroy(StainShapes[i]);
                StainShapes[i] = null;
            }
            for (int i = 0; i < WallShapes.Length; i++)
            {
                if (WallShapes[i]) Object.Destroy(WallShapes[i]);
                WallShapes[i] = null;
            }
            _sides = _tried = 0;
            _nextSide = 0;
            _stainsTold = false;
            if (_holder) Object.Destroy(_holder);
            _holder = null;
            _tails = _drops = null;
            foreach (var made in new Object[] { _flare, _clear, _ball, _ring, _disc })
                if (made) Object.Destroy(made);
            _flare = _clear = null;
            if (!keep)
            {
                Staying.Clear();
                GooPool.Clear();
                for (int i = 0; i < MostStayed; i++)
                {
                    Taken[i] = false;
                    var one = Stayed[i];
                    if (one == null) continue;
                    if (one.Object) Object.Destroy(one.Object);
                    if (one.Mesh) Object.Destroy(one.Mesh);
                    Stayed[i] = null;
                }
                if (_stays) Object.Destroy(_stays);
                _stays = null;
                foreach (var made in new Object[] { _wet, _strong, _shade })
                    if (made) Object.Destroy(made);
                _wet = _strong = null;
                _shade = null;
            }
            Look = 0;
            _ball = _ring = _disc = null;
            _plan = null;
        }

        internal static string Debug() =>
            !_holder ? "" : $"; {SplatsLying} splats, {Waiting.Count} waiting, {SlicksLying} slicks, {BurstsPlayed} bursts, {MostShown} puffs at most, {_sides} of {_tried} from the side";
    }
}
