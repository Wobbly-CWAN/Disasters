using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
// A mesh's arrays as the game takes them. On Game Pass ours would be copied into a new one at every handing over, so one of the
// game's is kept beside each and filled; on Steam ours are the game's own.
#if NET6_0_OR_GREATER
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Vectors = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector3>;
using Coordinates = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector2>;
using Tints = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Color32>;
using Numbers = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>;
#else
using Vectors = UnityEngine.Vector3[];
using Coordinates = UnityEngine.Vector2[];
using Tints = UnityEngine.Color32[];
using Numbers = System.Int32[];
#endif

namespace Disasters.Weather
{
    /// <summary>Draws the sea round each gameplay camera in place of the game's middle tile: with the game's own sea material,
    /// and over it our layers: the storm's shading with the white tops, and the foam lines. Under it, its depth.</summary>
    internal static class WaveView
    {
        private const float Snap = 10f, Over = 0.03f;
        // The sea is drawn into the depth buffer first, so a near wave really hides what is behind it.
        private const bool DepthFirst = true;
        private const float LongestGap = 0.25f;

        // Near ripples, far ripples, streaks and foam lines, by WaveLay's numbers: each its own small mesh, the sea's near
        // points with other picture coordinates.
        private sealed class Skin
        {
            internal readonly Vector3[] Vertices;
            internal readonly Vector2[] Uv;
            internal readonly Color32[] Colours;
            internal Mesh Mesh;
            internal Vectors KeptVertices;
            internal Coordinates KeptUv;
            internal Tints KeptColours;

            internal Skin(int layer)
            {
                int count = WaveGrid.Layers[layer].Points.Length;
                Vertices = new Vector3[count];
                Uv = new Vector2[count];
                Colours = new Color32[count];
            }
        }

        // One foam layer of a surge's strip: some of each column's points with their own picture places.
        private sealed class FrontSkin
        {
            internal readonly Vector3[] Vertices;
            internal readonly Vector2[] Uv;
            internal readonly Color32[] Colours;
            internal readonly int[] Triangles;
            internal Mesh Mesh;
            internal Vectors KeptVertices;
            internal Coordinates KeptUv;
            internal Tints KeptColours;
            internal Numbers KeptTriangles;
            // Whether any of it shows, by the fill and as last handed over.
            internal bool Worn, Shown;

            internal FrontSkin(int layer)
            {
                int rows = WaveStrip.LayerRows[layer], count = FrontLine.Columns * rows;
                Vertices = new Vector3[count];
                Uv = new Vector2[count];
                Colours = new Color32[count];
                Triangles = new int[Indices(rows)];
            }
        }

        // The strip along a surge's front, beside a view's sheet: the strip, the depth it writes first, and its foam.
        private sealed class Front
        {
            internal readonly WaveStrip Strip = new WaveStrip();
            // The strip's toe and crest as last handed over, for the spray.
            internal readonly FrontEdge Edge = new FrontEdge();
            internal readonly Vector3[] Vertices = new Vector3[WaveFront.Points];
            internal readonly Color32[] Colours = new Color32[WaveFront.Points];
            internal readonly int[] Triangles = new int[Indices(WaveFront.Stride)],
                Depth = new int[Indices(WaveFront.Solid + 1)];
            internal readonly FrontSkin[] Layers = Skins();
            internal Mesh Mesh, DepthMesh;
            internal Vectors KeptVertices, KeptDepth;
            internal Tints KeptColours;
            internal Numbers KeptTriangles, KeptDepthTriangles;
            // What the index arrays were made for; and whether they have to be handed over again.
            internal readonly bool[] Break = new bool[FrontLine.Columns];
            internal int Columns = -1, Count;
            internal bool Changed;
            internal double Ms;
        }

        private static FrontSkin[] Skins()
        {
            var skins = new FrontSkin[WaveStrip.Layers];
            for (int q = 0; q < skins.Length; q++) skins[q] = new FrontSkin(q);
            return skins;
        }

        // The picture a layer of the strip wears.
        private static int Wears(int layer) => layer < WaveStrip.FootBig ? FaceAt : layer < WaveStrip.CapBig ? FootAt : BreakerAt;

        private static int Indices(int rows) => (FrontLine.Columns - 1) * (rows - 1) * 6;

        // Two triangles for every quad of the columns in use; the rest are points.
        private static void Join(int[] into, int stride, int first, int rows, int count, bool[] breaks)
        {
            Array.Clear(into, 0, into.Length);
            for (int c = 0; c + 1 < count; c++)
            {
                if (breaks[c]) continue;
                int at = c * (rows - 1) * 6;
                for (int r = 0; r + 1 < rows; r++, at += 6)
                {
                    int a = c * stride + first + r, b = a + stride;
                    into[at] = a;
                    into[at + 1] = b;
                    into[at + 2] = b + 1;
                    into[at + 3] = a;
                    into[at + 4] = b + 1;
                    into[at + 5] = a + 1;
                }
            }
        }

        // On the worker, before the sheet.
        private static void FillFront(Front front, SeaShape waves, double cx, double cz, double time, in WaveLook look)
        {
            var clock = Stopwatch.StartNew();
            var strip = front.Strip;
            WaveFront.Fill(strip, waves, cx, cz, time, look);
            int count = strip.Count;
            front.Count = count;
            if (count == 0) return;
            float[] p = strip.Positions;
            byte[] c = strip.Colours;
            for (int i = 0; i < count * WaveFront.Stride; i++)
            {
                front.Vertices[i] = new Vector3 { x = p[i * 3], y = p[i * 3 + 1], z = p[i * 3 + 2] };
                front.Colours[i] = new Color32 { r = c[i * 4], g = c[i * 4 + 1], b = c[i * 4 + 2], a = c[i * 4 + 3] };
            }
            var dim = (byte)(255 * (1 - 0.75 * look.Night) + 0.5);
            for (int q = 0; q < WaveStrip.Layers; q++)
            {
                var layer = front.Layers[q];
                layer.Worn = strip.Worn[q];
                if (!layer.Worn) continue;
                int rows = WaveStrip.LayerRows[q];
                float[] laid = strip.Uv[q];
                byte[] opacity = strip.Alpha[q];
                for (int column = 0; column < count; column++)
                    for (int r = 0; r < rows; r++)
                    {
                        int i = column * rows + r;
                        layer.Vertices[i] = front.Vertices[column * WaveFront.Stride + WaveFront.Apron + r];
                        layer.Colours[i] = new Color32 { r = dim, g = dim, b = dim, a = opacity[i] };
                        layer.Uv[i] = new Vector2 { x = laid[i * 2], y = laid[i * 2 + 1] };
                    }
            }
            bool same = front.Columns == count;
            for (int i = 0; same && i < count; i++) same = front.Break[i] == strip.Line.Break[i];
            if (!same)
            {
                front.Columns = count;
                Array.Copy(strip.Line.Break, front.Break, count);
                Join(front.Triangles, WaveFront.Stride, 0, WaveFront.Stride, count, front.Break);
                Join(front.Depth, WaveFront.Stride, WaveFront.Apron, WaveFront.Solid + 1, count, front.Break);
                for (int q = 0; q < WaveStrip.Layers; q++)
                    Join(front.Layers[q].Triangles, WaveStrip.LayerRows[q], 0, WaveStrip.LayerRows[q], count, front.Break);
                front.Changed = true;
            }
            front.Ms = clock.Elapsed.TotalMilliseconds;
        }

        private static Mesh NewMesh(string name, Vector3[] vertices)
        {
            var mesh = new Mesh { hideFlags = HideFlags.DontUnloadUnusedAsset, name = name };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            return mesh;
        }

        // The strip's meshes, with no triangles until there is a front.
        private static void Make(Front front)
        {
            front.Mesh = NewMesh("Disasters front", front.Vertices);
            front.DepthMesh = NewMesh("Disasters front depth", front.Vertices);
            front.KeptVertices = Keep(front.Vertices);
            front.KeptDepth = Keep(front.Vertices);
            front.KeptColours = Keep(front.Colours);
            front.KeptTriangles = Keep(front.Triangles);
            front.KeptDepthTriangles = Keep(front.Depth);
            for (int q = 0; q < WaveStrip.Layers; q++)
            {
                var layer = front.Layers[q];
                layer.Mesh = NewMesh("Disasters front layer " + q, layer.Vertices);
                layer.KeptVertices = Keep(layer.Vertices);
                layer.KeptColours = Keep(layer.Colours);
                layer.KeptUv = Keep(layer.Uv);
                layer.KeptTriangles = Keep(layer.Triangles);
            }
        }

        /// <summary>The front's toe and crest as this camera draws them; null without a sea of its own.</summary>
        internal static FrontEdge EdgeOf(Camera camera) => Views.TryGetValue(camera.GetInstanceID(), out var view) ? view.Front.Edge : null;

        private static void HandFront(Front front)
        {
            front.Edge.Count = 0;
            if (front.Count == 0) return;
            front.Edge.Take(front.Strip);
            long from = Stopwatch.GetTimestamp();
            bool changed = front.Changed;
            front.Changed = false;
            front.Mesh.vertices = Hand(front.Vertices, front.KeptVertices);
            front.Mesh.colors32 = Hand(front.Colours, front.KeptColours);
            front.DepthMesh.vertices = Hand(front.Vertices, front.KeptDepth);
            if (changed)
            {
                front.Mesh.triangles = Hand(front.Triangles, front.KeptTriangles);
                front.DepthMesh.triangles = Hand(front.Depth, front.KeptDepthTriangles);
            }
            var around = new Bounds(Vector3.zero, Vector3.one * (float)(4 * WaveGrid.Rim));
            front.Mesh.bounds = front.DepthMesh.bounds = around;
            foreach (var layer in front.Layers)
            {
                // The triangles always: they are handed over only when the columns change.
                if (changed) layer.Mesh.triangles = Hand(layer.Triangles, layer.KeptTriangles);
                layer.Shown = layer.Worn;
                if (!layer.Shown) continue;
                layer.Mesh.vertices = Hand(layer.Vertices, layer.KeptVertices);
                layer.Mesh.colors32 = Hand(layer.Colours, layer.KeptColours);
                layer.Mesh.uv = Hand(layer.Uv, layer.KeptUv);
                layer.Mesh.bounds = around;
            }
            FrontFills++;
            FrontMs += front.Ms;
            FrontMost = Math.Max(FrontMost, front.Ms);
            FrontMeshMs += (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency;
        }

        // After everything the sheet draws: the depth, the strip, the streaks, the foot's foam and the cap's.
        private static void DrawFront(View view, int layer, Camera camera, int queue)
        {
            var front = view.Front;
            var surge = Sea.Surging;
            if (front.Count == 0 || surge == null || !(surge.Left > 0) || !_front) return;
            var at = new Vector3(view.X, 0f, view.Z);
            if (_frontDepth)
            {
                _frontDepth.renderQueue = queue + 6;
                Submit(front.DepthMesh, at, _frontDepth, layer, camera, null);
            }
            _front.renderQueue = queue + 7;
            Submit(front.Mesh, at, _front, layer, camera, null);
            for (int q = 0; q < WaveStrip.Layers; q++)
            {
                int picture = Wears(q);
                if (_uploaded <= picture || !front.Layers[q].Shown) continue;
                var material = _frontLayers[q];
                material.renderQueue = queue + (picture == FaceAt ? 8 : picture == FootAt ? 9 : 10);
                Submit(front.Layers[q].Mesh, at, material, layer, camera, null);
            }
        }

        // The pictures a surge's strip wears, by layer.
        private static void Dress()
        {
            for (int q = 0; q < WaveStrip.Layers; q++)
            {
                int picture = Wears(q);
                if (_frontLayers[q] && _uploaded > picture) _frontLayers[q].mainTexture = Textures[picture];
            }
        }

        // One per camera: its mesh, and the one job that fills the next.
        private sealed class View
        {
            internal readonly WaveSheet Sheet = new WaveSheet();
            internal readonly Vector3[] Vertices = new Vector3[WaveGrid.Points], Normals = new Vector3[WaveGrid.Points];
            internal readonly Vector2[] Uv = new Vector2[WaveGrid.Points];
            internal readonly Color32[] Colours = new Color32[WaveGrid.Points];
            internal readonly Skin[] Layers = { new Skin(0), new Skin(1), new Skin(2), new Skin(3) };
            internal Mesh Mesh;
            internal Vectors KeptVertices, KeptNormals;
            internal Coordinates KeptUv;
            internal Tints KeptColours;
            internal readonly Front Front = new Front();
            internal readonly V3[] People = new V3[16];
            // The sea's level the mesh was filled at, and the next one's.
            internal float Level, NextLevel;
            internal bool Relaid;
            internal bool Busy;
            internal volatile bool Done;
            internal volatile Exception Error;
            internal float X, Z, NextX, NextZ;
            internal double Ms;
            internal float Filled;
        }

        // The motorboat's and the transport boat's.
        private static readonly Mesh[] LidMeshes = new Mesh[2];
        /// <summary>For the self-test.</summary>
        internal static int LidsDrawn { get; private set; }
        // Over the holes of the game's tile; and whether that tile's mesh is the one they were measured on.
        private static readonly Mesh[] HoleMeshes = new Mesh[SeaHoles.Count];
        private static bool _holedTile, _saidHoles;
        private const double HoleFar = 1500;
        /// <summary>For the self-test: the holes' lids drawn, and the cameras found down in a hole.</summary>
        internal static int HoleLidsDrawn { get; private set; }
        internal static int FlatUnder { get; private set; }
        // Only while the sea is at its own level: raised, a flooded hole is meant to look it.
        internal static bool HolesOpen => _holedTile && !RaisedSea.Up && Sea.Surging == null;
        private static readonly Dictionary<int, View> Views = new Dictionary<int, View>();
        private static ModCameraHook _before, _after;
        // By camera: the fog after every mod's writing, for the next fill.
        private static readonly Dictionary<int, WaveFog> Fogs = new Dictionary<int, WaveFog>();
        // By the camera's game object: the game gets no water for it.
        private static readonly Dictionary<int, bool> Dried = new Dictionary<int, bool>();
        private static ModCameraHook _fog;
        // By camera: how much of the storm's farther fog it has, 0 to 1; the game's fog end while a camera draws with ours.
        private static readonly Dictionary<int, float> Shares = new Dictionary<int, float>();
        private static ModCameraHook _farther, _fartherBack;
        private const float SurgeFog = 1800, FarPast = 300, FarPerMetre = 10;
        private static float _savedFog, _savedFar;
        private static bool _fogSaved;
        internal static bool FogPushed => _fogSaved;
        private static Camera _lens;
        private static PatchGroup _underwater;
        private static MethodBase _setWater;
        private static bool _patched;
        private static Material _crest, _depth, _lace, _streaks, _front, _frontDepth;
        private static readonly Material[] _frontLayers = new Material[WaveStrip.Layers];
        // By set, near then far, and by the older and the newer of the two pictures shown at once.
        private static readonly Material[] Ripple = new Material[4];
        private static bool _saidNoDepth;
        // The foam lines, the streaks, then both ripple sets. Kept for the process: made once, on a worker, one upload a frame.
        private const int LinesAt = 0, StreaksAt = 1, BreakerAt = 2, FootAt = 3, FaceAt = 4, RipplesAt = 5,
                          PictureCount = RipplesAt + 2 * WavePictures.RippleFrames;
        private static readonly Texture2D[] Textures = new Texture2D[PictureCount];
        private static readonly Color32[][] Pixels = new Color32[PictureCount][];
        private static volatile int _painted;
        private static volatile Exception _pictureError;
        private static bool _drawingPictures;
        private static int _uploaded, _uploadedIn = -1;
        // When each of the sea's pictures came, for their fading in.
        private const float FadeIn = 8f;
        private static float _ripplesSince, _linesSince, _streaksSince;
        private static MaterialPropertyBlock _block;
        private static MeshRenderer _tile;
        // What the game's own camera reads off the sea's tile when its eye is under it.
        private static WaterDataScriptableObject _seaData;
        private static bool _searched, _hid, _was;
        // The tile's reflection probe; not typed as one, so that this class loads on a game without them.
        private static Component _probe;
        private static bool _saidNoTexture;
        private static double _jobMs;
        private static int _jobs;
        /// <summary>For the self-test: the fog's end and the far plane a camera last drew with, and the storm's own fog held
        /// under a surge, to be timed against.</summary>
        internal static float SeenEnd, SeenFar;
        internal static bool HoldFog;

        /// <summary>There is a tile to stand in for, and the hooks are on.</summary>
        internal static bool Ready => _before != null && _tile;
        /// <summary>For the self-test and the console.</summary>
        internal static int Draws { get; private set; }
        internal static double JobMs => _jobMs;
        internal static int Jobs => _jobs;
        internal static double MeanJobMs => _jobs == 0 ? 0 : _jobMs / _jobs;
        /// <summary>The strips filled, the worker's time and its most, and the main thread's handing them over.</summary>
        internal static int FrontFills { get; private set; }
        internal static double FrontMs { get; private set; }
        internal static double FrontMost { get; private set; }
        internal static double FrontMeshMs { get; private set; }
        /// <summary>For the self-test: the columns a camera's strip has.</summary>
        internal static int FrontColumns
        {
            get
            {
                int most = 0;
                foreach (var view in Views.Values) most = Math.Max(most, view.Front.Count);
                return most;
            }
        }
        /// <summary>By whether the centre had moved (1) or not (0): the worker's fills, their time, and the main thread's time
        /// handing the meshes over.</summary>
        internal static readonly int[] Fills = new int[2];
        internal static readonly double[] FillMs = new double[2], MeshMs = new double[2], FillMost = new double[2], MeshMost = new double[2];
        /// <summary>The pictures on the graphics card, the main thread's time uploading them and compressing one.</summary>
        internal static int PicturesUp => _uploaded;
        internal static int PictureSlots => PictureCount;
        internal static double PictureMs { get; private set; }
        internal static double PictureMost { get; private set; }
        internal static double CompressMost { get; private set; }
        internal static long PictureBytes { get; private set; }

        internal static void ResetTimes()
        {
            FrontFills = 0;
            FrontMs = FrontMost = FrontMeshMs = 0;
            for (int i = 0; i < 2; i++)
            {
                Fills[i] = 0;
                FillMs[i] = MeshMs[i] = FillMost[i] = MeshMost[i] = 0;
            }
        }

        /// <summary>The bytes of every camera's mesh arrays, as handed to the graphics card.</summary>
        internal static long MeshBytes()
        {
            long one = (long)WaveGrid.Points * (12 + 12 + 8 + 4) + WaveGrid.Triangles.Length * 2;
            foreach (var layer in WaveGrid.Layers) one += layer.Points.Length * (12 + 8 + 4) + layer.Triangles.Length * 2;
            return one * Views.Count;
        }
        /// <summary>The main thread's time in both hooks, all cameras.</summary>
        internal static double MainMs { get; private set; }
        internal static MeshRenderer Tile => _tile;
        internal static bool Hooked => _before != null || _after != null;

        /// <summary>Another world has another sea.</summary>
        internal static void Forget()
        {
            _tile = null;
            _seaData = null;
            _probe = null;
            _searched = false;
            _holedTile = false;
        }

        /// <summary>Outside rendering. Safe to call every frame.</summary>
        internal static void Start()
        {
            if (!_tile && !_searched) Find();
            if (_before != null || !_tile) return;
            _block = new MaterialPropertyBlock();
            var shader = Shader.Find("Sprites/Default");
            if (shader)
            {
                // Its own picture is plain white.
                _crest = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset, renderQueue = 3001 };
                _lace = Layered(shader);
                _streaks = Layered(shader);
                for (int i = 0; i < Ripple.Length; i++) Ripple[i] = Layered(shader);
                if (_uploaded > LinesAt) _lace.mainTexture = Textures[LinesAt];
                if (_uploaded > StreaksAt) _streaks.mainTexture = Textures[StreaksAt];
                _front = Layered(shader);
                for (int q = 0; q < WaveStrip.Layers; q++) _frontLayers[q] = Layered(shader);
                Dress();
                Pictures();
            }
            else WeatherModule.Write.LogWarning("waves: no crests, the shader is missing");
            var hidden = Shader.Find("Hidden/Internal-Colored");
            if (hidden)
            {
                // Writes the depth and nothing else.
                _depth = new Material(hidden) { hideFlags = HideFlags.DontUnloadUnusedAsset };
                _depth.SetInt("_SrcBlend", (int)BlendMode.Zero);
                _depth.SetInt("_DstBlend", (int)BlendMode.One);
                _depth.SetInt("_ZWrite", 1);
                _depth.SetInt("_ZTest", (int)CompareFunction.LessEqual);
                _depth.SetInt("_Cull", (int)CullMode.Off);
                _depth.SetFloat("_ZBias", 1f);
                // The strip's own copy: its draw is queued later.
                _frontDepth = new Material(_depth) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            }
            else if (!_saidNoDepth)
            {
                _saidNoDepth = true;
                WeatherModule.Write.LogWarning("waves: a near wave won't hide far ones, a shader is missing");
            }
            Patch();
            // After the game and before the mod's other fog (20), which starts from ours; the fog's note (30) sees both.
            _farther = ModCameras.OnBeforeRender(WeatherModule.Mod, "disasters sea storm fog", FogBefore, 10);
            _fartherBack = ModCameras.OnAfterRender(WeatherModule.Mod, "disasters sea storm fog back", _ => FogBack(), 30);
            _before = ModCameras.OnBeforeRender(WeatherModule.Mod, "disasters sea", Before);
            // After every mod that writes the fog.
            _fog = ModCameras.OnBeforeRender(WeatherModule.Mod, "waves fog", NoteFog, 30);
            _after = ModCameras.OnAfterRender(WeatherModule.Mod, "disasters sea", _ => Restore());
        }

        private static Material Layered(Shader shader) => new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset };

        /// <summary>Safe to call twice.</summary>
        internal static void Stop()
        {
            FogBack();
            _farther?.Dispose();
            _fartherBack?.Dispose();
            _farther = _fartherBack = null;
            Shares.Clear();
            Restore();
            Dried.Clear();
            Unpatch();
            _before?.Dispose();
            _after?.Dispose();
            _fog?.Dispose();
            _before = _after = _fog = null;
            Fogs.Clear();
            // A job still running fills its own view, which nobody looks at again.
            foreach (var view in Views.Values)
            {
                if (view.Mesh) Object.Destroy(view.Mesh);
                foreach (var layer in view.Layers)
                    if (layer.Mesh) Object.Destroy(layer.Mesh);
                if (view.Front.Mesh) Object.Destroy(view.Front.Mesh);
                if (view.Front.DepthMesh) Object.Destroy(view.Front.DepthMesh);
                foreach (var layer in view.Front.Layers)
                    if (layer.Mesh) Object.Destroy(layer.Mesh);
            }
            Views.Clear();
            foreach (var mesh in LidMeshes)
                if (mesh) Object.Destroy(mesh);
            Array.Clear(LidMeshes, 0, LidMeshes.Length);
            foreach (var mesh in HoleMeshes)
                if (mesh) Object.Destroy(mesh);
            Array.Clear(HoleMeshes, 0, HoleMeshes.Length);
            if (_crest) Object.Destroy(_crest);
            if (_depth) Object.Destroy(_depth);
            if (_lace) Object.Destroy(_lace);
            if (_streaks) Object.Destroy(_streaks);
            foreach (var material in Ripple)
                if (material) Object.Destroy(material);
            Array.Clear(Ripple, 0, Ripple.Length);
            if (_front) Object.Destroy(_front);
            if (_frontDepth) Object.Destroy(_frontDepth);
            foreach (var material in _frontLayers)
                if (material) Object.Destroy(material);
            Array.Clear(_frontLayers, 0, _frontLayers.Length);
            _crest = _depth = _lace = _streaks = _front = _frontDepth = null;
        }

        // The game blurs and tints any camera under its flat sea level, also one in a trough of ours.
        private static void Patch()
        {
            if (_patched) return;
            if (_underwater == null)
            {
                _underwater = ModPatches.Group(WeatherModule.Mod, "waves underwater", group =>
                {
                    _setWater = group.Method(typeof(GameplayCameraWater), "SetWaterData");
                    group.Patch(_setWater, prefix: new HarmonyMethod(typeof(WaveView), nameof(NoWater)));
                });
                _patched = _underwater.Active;
                return;
            }
            if (!_underwater.Active) return;
            try
            {
                _underwater.Harmony.Patch(_setWater, prefix: new HarmonyMethod(typeof(WaveView), nameof(NoWater)));
                _patched = true;
            }
            catch (Exception e) { WeatherModule.Write.LogWarning("waves: the game's underwater view can't be held back: " + e.Message); }
        }

        private static void Unpatch()
        {
            if (!_patched) return;
            _patched = false;
            _underwater.Harmony.Unpatch(_setWater, HarmonyPatchType.All, _underwater.Harmony.Id);
        }

        private static void NoWater(GameplayCameraWater __instance, ref WaterDataScriptableObject __0)
        {
            if (!__instance) return;
            if (Dried.TryGetValue(__instance.gameObject.GetInstanceID(), out bool dry) && dry)
            {
                // Higher than the sea is a pond's business.
                if (__instance.transform.position.y < Sea.Level + 0.1) __0 = null;
                return;
            }
            // A surge's water stands over the game's tile until the level takes it over, so the game finds none there.
            if (__0 || Sea.Surging == null) return;
            var eye = __instance.transform.position;
            if (eye.y >= Sea.Level && eye.y < Sea.LevelAt(eye.x, eye.z, Sea.PictureTime) && !Sea.IsDry(eye)) __0 = _seaData;
        }

        /// <summary>The fog of this camera as last noted.</summary>
        internal static WaveFog FogOf(Camera camera) => camera && Fogs.TryGetValue(camera.GetInstanceID(), out var fog) ? fog : Fog();

        private static void NoteFog(ModCamera camera)
        {
            if (camera.Camera) Fogs[camera.Camera.GetInstanceID()] = Fog();
        }

        private static WaveFog Fog() => new WaveFog
        {
            Mode = RenderSettings.fog ? (int)RenderSettings.fogMode : WaveFog.None,
            Start = RenderSettings.fogStartDistance, End = RenderSettings.fogEndDistance, Density = RenderSettings.fogDensity,
            R = RenderSettings.fogColor.r, G = RenderSettings.fogColor.g, B = RenderSettings.fogColor.b,
        };

        // The middle one of the game's sea tiles.
        private static void Find()
        {
            _searched = true;
            foreach (var water in Object.FindObjectsOfType<global::Water>())
            {
                var parent = water.transform.parent;
                if (!parent || parent.name != "WaterBounds") continue;
                var box = water.GetComponentInChildren<BoxCollider>();
                if (!box || Mathf.Abs(box.bounds.center.x) > box.bounds.extents.x || Mathf.Abs(box.bounds.center.z) > box.bounds.extents.z) continue;
                _tile = water.GetComponentInChildren<MeshRenderer>();
                _seaData = water.GetWaterDataScriptableObject();
                break;
            }
            if (!_tile)
            {
                WeatherModule.Write.LogWarning("waves: the game's sea wasn't found, so the boats move but the sea looks flat");
                return;
            }
            NoteHoles();
            try { FindProbe(); }
            catch (TypeLoadException e) { NoTexture(e.Message); }
        }

        // Before any raise closes them; found while closed, the tile had them.
        private static void NoteHoles()
        {
            var filter = _tile.GetComponent<MeshFilter>();
            var mesh = filter ? filter.sharedMesh : null;
            string name = mesh ? mesh.name : "none";
            _holedTile = name.StartsWith("WaterTunnelCut", StringComparison.Ordinal) || name == "Disasters closed sea";
            if (_holedTile || _saidHoles) return;
            _saidHoles = true;
            WeatherModule.Write.LogWarning($"waves: the sea's tile has the mesh '{name}', not the one with the holes, so the tunnel may look flooded");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void FindProbe()
        {
            _probe = _tile.GetComponentInParent<WobblyPlanarReflectionProbe>();
            // Game 0.9.6.5 has no such class. Kept out of line, so that only this and Mirrored fail to compile there.
            if (!_probe) NoTexture("no probe on the sea");
        }

        private static void NoTexture(string why)
        {
            if (_saidNoTexture) return;
            _saidNoTexture = true;
            WeatherModule.Write.LogInfo($"waves: the sea takes the reflection its tile last had, so split screen may show another player's ({why})");
        }

        private static void Before(ModCamera camera)
        {
            try
            {
                var game = ModInterop.As<GameplayCamera>(camera.GameCamera);
                int body = game ? game.gameObject.GetInstanceID() : 0;
                if (!Sea.Drawn || !_tile || camera.Camera && Sea.IsDry(camera.Camera.transform.position))
                {
                    Dried.Remove(body);
                    return;
                }
                // Caves and the city tunnel keep the tile's own cut-out, in our colour. So does a camera down in one of its holes,
                // where those triggers end too low, or lag.
                bool hole = false;
                if (HolesOpen && camera.Camera)
                {
                    var at = camera.Camera.transform.position;
                    hole = SeaHoles.Under(at.x, at.y, at.z);
                    if (hole) FlatUnder++;
                }
                if (camera.InAmbientTrigger || hole)
                {
                    Dried.Remove(body);
                    if (camera.Camera && Sea.Share > 0) Flat(camera.Camera);
                    return;
                }
                long began = Stopwatch.GetTimestamp();
                var clock = Stopwatch.StartNew();
                var eye = camera.Camera.transform.position;
                double over = eye.y - Sea.LevelAt(eye.x, eye.z, Sea.PictureTime);
                var player = camera.Player;
                double dry = WaveGrid.Dry(over, over - WaveField.Height(eye.x, eye.z, Sea.PictureTime),
                                          player != null && WaveBoats.Aboard.Contains(player));
                if (body != 0) Dried[body] = dry > 0.5;
                Draw(camera.Camera, dry);
                MainMs += clock.Elapsed.TotalMilliseconds;
                SeaCost.Add(SeaCost.Slot.WaveView, began);
            }
            catch (Exception e) { Sea.Fail(e); }
        }

        private static void Draw(Camera camera, double dry)
        {
            int id = camera.GetInstanceID();
            if (!Views.TryGetValue(id, out var view)) Views[id] = view = new View();
            var eye = camera.transform.position;
            if (view.Mesh == null)
            {
                Aim(view, eye);
                Job(view, camera, dry, Sea.PictureTime)();
                if (view.Error != null) throw view.Error;
                view.Mesh = new Mesh { hideFlags = HideFlags.DontUnloadUnusedAsset, name = "Disasters sea" };
                view.Mesh.MarkDynamic();
                view.Mesh.vertices = view.Vertices;
                view.Mesh.triangles = WaveGrid.Triangles;
                view.KeptVertices = Keep(view.Vertices);
                view.KeptNormals = Keep(view.Normals);
                view.KeptColours = Keep(view.Colours);
                view.KeptUv = Keep(view.Uv);
                for (int q = 0; q < 4; q++)
                {
                    var skin = view.Layers[q];
                    skin.Mesh = new Mesh { hideFlags = HideFlags.DontUnloadUnusedAsset, name = "Disasters sea layer " + q };
                    skin.Mesh.MarkDynamic();
                    skin.Mesh.vertices = skin.Vertices;
                    skin.Mesh.triangles = WaveGrid.Layers[q].Triangles;
                    skin.KeptVertices = Keep(skin.Vertices);
                    skin.KeptColours = Keep(skin.Colours);
                    skin.KeptUv = Keep(skin.Uv);
                }
                Make(view.Front);
                view.Done = true;
            }
            if (view.Done)
            {
                if (view.Error != null) throw view.Error;
                view.Done = view.Busy = false;
                _jobMs += view.Ms;
                _jobs++;
                long from = Stopwatch.GetTimestamp();
                view.Mesh.vertices = Hand(view.Vertices, view.KeptVertices);
                view.Mesh.normals = Hand(view.Normals, view.KeptNormals);
                view.Mesh.colors32 = Hand(view.Colours, view.KeptColours);
                view.Mesh.uv = Hand(view.Uv, view.KeptUv);
                foreach (var skin in view.Layers)
                {
                    skin.Mesh.vertices = Hand(skin.Vertices, skin.KeptVertices);
                    skin.Mesh.colors32 = Hand(skin.Colours, skin.KeptColours);
                    if (view.Relaid) skin.Mesh.uv = Hand(skin.Uv, skin.KeptUv);
                }
                view.Level = view.NextLevel;
                HandFront(view.Front);
                double handed = (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency;
                int moved = view.Relaid ? 1 : 0;
                Fills[moved]++;
                FillMs[moved] += view.Ms;
                FillMost[moved] = Math.Max(FillMost[moved], view.Ms);
                MeshMs[moved] += handed;
                MeshMost[moved] = Math.Max(MeshMost[moved], handed);
                view.X = view.NextX;
                view.Z = view.NextZ;
                // Centred where the tile's are: Unity picks probes and sorts the see-through by that point.
                view.Mesh.bounds = new Bounds(_tile.bounds.center - new Vector3(view.X, Height(view), view.Z),
                                              Vector3.one * (float)(4 * WaveGrid.Rim));
                foreach (var skin in view.Layers) skin.Mesh.bounds = view.Mesh.bounds;
            }
            if (!view.Busy)
            {
                view.Busy = true;
                Aim(view, eye);
                var job = Job(view, camera, dry, Sea.PictureTime + Time.deltaTime);
                ThreadPool.QueueUserWorkItem(_ => job());
            }
            var sea = _tile.sharedMaterial;
            // A camera whose after-hook never came would otherwise leave our own "hidden" to be remembered as the tile's.
            Restore();
            Hide();
            var at = new Vector3(view.X, Height(view), view.Z);
            // The game's slow bob while the waves are low, so that the hand-back can't be seen.
            if (sea.HasProperty("_WaveMovement"))
                at.y += sea.GetFloat("_WaveMovement") * Mathf.Sin(Time.timeSinceLevelLoad) * (float)(1 - SeaShape.Smooth(0.2, 1, Sea.Height));
            int layer = _tile.gameObject.layer;
            // The game's own material, never written to; its block carries the reflection, and the game's bob is off.
            _tile.GetPropertyBlock(_block);
            _block.SetFloat("_WaveMovement", 0f);
            Darken(sea, camera);
            Mirror(camera);
            _block.SetFloat("_PlanarReflectionsVisible", _block.GetFloat("_PlanarReflectionsVisible")
                * (float)WaveGrid.Reflection(Sea.Height,
                camera.transform.position.y - LevelBy(camera)));
            if (DepthFirst && _depth)
            {
                _depth.renderQueue = sea.renderQueue - 1;
                Submit(view.Mesh, at, _depth, layer, camera, null);
                Lids(layer, camera, sea.renderQueue - 1);
            }
            if (_depth) HoleLids(layer, camera, sea.renderQueue - 1);
            Submit(view.Mesh, at, sea, layer, camera, _block);
            if (_crest)
            {
                // Right after the sea, whichever queue a graphics mod gave it.
                _crest.renderQueue = sea.renderQueue + 1;
                Submit(view.Mesh, at + Vector3.up * Over, _crest, layer, camera, null);
            }
            Upload();
            DrawLayers(view, at + Vector3.up * Over, layer, camera, sea.renderQueue);
            DrawFront(view, layer, camera, sea.renderQueue);
            Draws++;
        }

        // Where the sheet is drawn: at the tile, whose level a surge's hand-over moves faster than the jobs follow.
        private static float Height(View view) => Sea.Surging != null ? view.Level : _tile.transform.position.y;

        // The game's own mesh, its hole over the tunnel and all, drawn where the tile is. The waves' bob stays the game's.
        private static void Flat(Camera camera)
        {
            Restore();
            var filter = _tile.GetComponent<MeshFilter>();
            var mesh = filter ? filter.sharedMesh : null;
            if (!mesh) return;
            Hide();
            var sea = _tile.sharedMaterial;
            _tile.GetPropertyBlock(_block);
            Darken(sea, camera);
            Mirror(camera);
            var where = _tile.localToWorldMatrix;
            // A surge lifts the flat sea too, where this camera is.
            if (Sea.Surging != null) where = Matrix4x4.Translate(Vector3.up * (float)(LevelBy(camera) - Sea.Level)) * where;
            Submit(mesh, where, sea, _tile.gameObject.layer, camera, _block);
        }

        private static void Hide()
        {
            _was = _tile.forceRenderingOff;
            _hid = true;
            _tile.forceRenderingOff = true;
        }

        private static void Mirror(Camera camera)
        {
            if (!_probe) return;
            try
            {
                var texture = Mirrored(camera);
                if (texture) _block.SetTexture("_PlanarReflectionsTex", texture);
            }
            catch (MissingFieldException e)
            {
                _probe = null;
                NoTexture(e.Message);
            }
        }

#if NET6_0_OR_GREATER
        private static Il2CppStructArray<T> Keep<T>(T[] ours) where T : unmanaged => new Il2CppStructArray<T>(ours.Length);

        private static Il2CppStructArray<T> Hand<T>(T[] ours, Il2CppStructArray<T> kept) where T : unmanaged
        {
            ours.AsSpan().CopyTo(kept.AsSpan());
            return kept;
        }
#else
        private static T[] Keep<T>(T[] ours) => ours;

        private static T[] Hand<T>(T[] ours, T[] kept) => kept;
#endif

        // The level where a camera is.
        private static double LevelBy(Camera camera)
        {
            var at = camera.transform.position;
            return Sea.LevelAt(at.x, at.z, Sea.PictureTime);
        }

        // The storm's water is darker. In the block only, which is read afresh from the tile every frame.
        private static void Darken(Material sea, Camera camera)
        {
            float storm = (float)Sea.Share * Mathf.Clamp01((float)Tuning.WaveDark);
            if (!(storm > 0) || !sea.HasProperty("_WaterColour") || !sea.HasProperty("_EdgeColour") || !sea.HasProperty("_FoamColour")) return;
            // Not _WaterDepth: the shader's opacity comes from it.
            float deep = (float)SeaColour.Deep(RaisedSea.Up, LevelBy(camera), Sea.Height);
            _block.SetColor("_WaterColour", Color.Lerp(sea.GetColor("_WaterColour"), new Color(0f, 0.30f * deep, 0.64f * deep), storm));
            _block.SetColor("_EdgeColour", Color.Lerp(sea.GetColor("_EdgeColour"), new Color(0.04f * deep, 0.34f * deep, 0.68f * deep), storm));
            var foam = sea.GetColor("_FoamColour");
            float less = 1 - 0.9f * storm;
            _block.SetColor("_FoamColour", new Color(foam.r * less, foam.g * less, foam.b * less, foam.a));
        }

        // The storm's own fog ends at about one wave and a half. Over the sea it ends farther off while a camera draws, and
        // is the game's again right after: the game dims its sun by this number.
        private static void FogBefore(ModCamera camera)
        {
            try
            {
                FogBack();
                if (!Sea.Drawn || camera.InAmbientTrigger || !camera.Camera
                    || !RenderSettings.fog || RenderSettings.fogMode != FogMode.Linear) return;
                int id = camera.Camera.GetInstanceID();
                Shares.TryGetValue(id, out float share);
                var eye = camera.Camera.transform.position;
                // Over land, the towns, it goes back to the game's.
                share = Mathf.MoveTowards(share, SeaDepth.At(eye.x, eye.z) > 0.05 ? 1f : 0f, 0.5f * Time.deltaTime);
                Shares[id] = share;
                float game = RenderSettings.fogEndDistance;
                float far = (float)WaveGrid.FogEnd(game, Sea.Height, Tuning.WaveFog, camera.Camera.farClipPlane);
                _savedFog = game;
                _fogSaved = true;
                float end = Mathf.Lerp(game, far, share);
                var surge = Sea.Surging;
                float open = surge == null || HoldFog ? 0 : (float)surge.Open(Sea.PictureTime);
                if (open > 0)
                {
                    // A surge's front is seen coming from far off, over land too; the far plane goes out with the fog, as far
                    // as the game sets it past its own.
                    end = Mathf.Lerp(end, Mathf.Max(end, SurgeFog), open);
                    var glass = camera.Camera;
                    _savedFar = glass.farClipPlane;
                    glass.farClipPlane = Mathf.Max(_savedFar, end + FarPast + FarPerMetre * Mathf.Max(0, eye.y));
                    _lens = glass;
                }
                RenderSettings.fogEndDistance = end;
                SeenEnd = end;
                SeenFar = camera.Camera.farClipPlane;
            }
            catch (Exception e) { Sea.Fail(e); }
        }

        private static void FogBack()
        {
            if (!_fogSaved) return;
            _fogSaved = false;
            RenderSettings.fogEndDistance = _savedFog;
            if (_lens) _lens.farClipPlane = _savedFar;
            _lens = null;
        }

        // An open boat's floor lies above the calm sea, but a crest inside its hull stands higher. A flat lid at the rail, seen
        // only by the depth buffer, keeps the sea behind it from being drawn; water over the rail still shows.
        private static void Lids(int layer, Camera camera, int queue)
        {
            foreach (var boat in WaveBoats.All)
            {
                if (!boat.Vehicle || !boat.Body) continue;
                var body = boat.Body.transform;
                if (body.up.y <= 0.5f) continue;
                string name = boat.Vehicle.name;
                var lid = name.Contains("Sea_MotorBoat") ? Lid(0, 1.31f, -3.78f, 2.94f, 1.30f)
                        : name.Contains("Sea_TransportBoat") ? Lid(1, 4.03f, -10.28f, 10.36f, 1.70f) : null;
                if (lid == null) continue;
                _depth.renderQueue = queue;
                Graphics.DrawMesh(lid, Matrix4x4.TRS(body.position, body.rotation, Vector3.one), _depth, layer, camera, 0, null,
                                  ShadowCastingMode.Off, false);
                LidsDrawn++;
            }
        }

        private static Mesh Lid(int kind, float half, float back, float front, float height)
        {
            if (LidMeshes[kind]) return LidMeshes[kind];
            var mesh = new Mesh { hideFlags = HideFlags.DontUnloadUnusedAsset, name = "Disasters boat lid " + kind };
            mesh.vertices = new[]
            {
                new Vector3(-half, height, back), new Vector3(-half, height, front), new Vector3(half, height, front), new Vector3(half, height, back),
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            return LidMeshes[kind] = mesh;
        }

        // Our sheet lies over the holes of the game's tile. A flat lid over each, seen only by the depth buffer, keeps the sea
        // under it from being drawn, so the way down stays visible.
        private static void HoleLids(int layer, Camera camera, int queue)
        {
            if (!HolesOpen) return;
            var eye = camera.transform.position;
            for (int hole = 0; hole < SeaHoles.Count; hole++)
            {
                if (SeaHoles.Away(hole, eye.x, eye.z) > HoleFar) continue;
                _depth.renderQueue = queue;
                Graphics.DrawMesh(HoleMesh(hole), Matrix4x4.identity, _depth, layer, camera, 0, null, ShadowCastingMode.Off, false);
                HoleLidsDrawn++;
            }
        }

        private static Mesh HoleMesh(int hole)
        {
            if (HoleMeshes[hole]) return HoleMeshes[hole];
            var outline = SeaHoles.Outline(hole);
            var corners = new Vector3[outline.Length / 2];
            float y = (float)(Sea.Flat + SeaHoles.Lid(hole));
            for (int i = 0; i < corners.Length; i++) corners[i] = new Vector3((float)outline[2 * i], y, (float)outline[2 * i + 1]);
            var mesh = new Mesh { hideFlags = HideFlags.DontUnloadUnusedAsset, name = "Disasters hole lid " + hole };
            mesh.vertices = corners;
            mesh.triangles = SeaHoles.Triangles(hole);
            return HoleMeshes[hole] = mesh;
        }

        // The moving pictures over the sea: two ripple sets, each two pictures of its loop fading into each other, then the
        // streaks and the foam lines.
        private static void DrawLayers(View view, Vector3 at, int layer, Camera camera, int queue)
        {
            if (!_lace) return;
            double height = Sea.Height;
            float ramp = _uploaded < PictureCount ? 0 : Faded(_ripplesSince);
            if (ramp > 0 && (height > 0.1 || Kept() > 0))
                for (int set = 0; set < 2; set++)
                {
                    double turns = Sea.PictureTime * WavePictures.RippleFrames / WavePictures.RippleLoop[set];
                    int frame = (int)(turns % WavePictures.RippleFrames);
                    float next = (float)(turns - Math.Floor(turns)),
                          strength = ramp * (float)Tuning.WaveRipples * 0.5f * (set == 0 ? 1.1f : 1.35f);
                    for (int i = 0; i < 2; i++)
                    {
                        var material = Ripple[set * 2 + i];
                        material.mainTexture = Textures[RipplesAt + set * WavePictures.RippleFrames
                                                        + (frame + i) % WavePictures.RippleFrames];
                        Layer(view.Layers[set == 0 ? WaveLay.Near : WaveLay.Far], material, queue + 2 + i,
                              strength * (i == 0 ? 1 - next : next), at, layer, camera);
                    }
                }
            if (_uploaded > StreaksAt)
                Layer(view.Layers[WaveLay.Streak], _streaks, queue + 4,
                      (float)(SeaShape.Smooth(2, 8, height) * 0.55 * Tuning.WaveFoam) * Faded(_streaksSince), at, layer, camera);
            if (_uploaded > LinesAt) Layer(view.Layers[WaveLay.Lace], _lace, queue + 5, Faded(_linesSince), at, layer, camera);
        }

        private static float Faded(float since) => Mathf.Clamp01((Time.unscaledTime - since) / FadeIn);

        // Soft ripples stay on a raised sea after the storm, so that flooded streets aren't glass.
        private static double Kept() => 0.5 * SeaColour.Hold(RaisedSea.Up, Sea.Level);

        private static void Layer(Skin sheet, Material material, int queue, float strength, Vector3 at, int layer, Camera camera)
        {
            if (strength <= 0.004f) return;
            material.renderQueue = queue;
            material.color = new Color(1, 1, 1, strength);
            Submit(sheet.Mesh, at, material, layer, camera, null);
        }

        // This camera's own mirror image; null when it has none yet.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Texture Mirrored(Camera camera)
        {
            var map = ((WobblyPlanarReflectionProbe)_probe)._camTextureMap;
            return map != null && map.TryGetValue(camera, out var texture) ? texture : null;
        }

        // Lit and sorted as the tile is, without shadows either way.
        private static void Submit(Mesh mesh, Vector3 at, Material material, int layer, Camera camera, MaterialPropertyBlock block) =>
            Submit(mesh, Matrix4x4.TRS(at, Quaternion.identity, Vector3.one), material, layer, camera, block);

        private static void Submit(Mesh mesh, Matrix4x4 where, Material material, int layer, Camera camera, MaterialPropertyBlock block)
        {
            var probes = _tile.lightProbeUsage == LightProbeUsage.UseProxyVolume ? LightProbeUsage.BlendProbes : _tile.lightProbeUsage;
            Graphics.DrawMesh(mesh, where, material, layer, camera, 0, block,
                              ShadowCastingMode.Off, false, _tile.probeAnchor ? _tile.probeAnchor : _tile.transform, probes);
        }

        // What the tile was is put back, not "shown": another mod may have hidden it.
        private static void Restore()
        {
            if (!_hid) return;
            _hid = false;
            if (_tile) _tile.forceRenderingOff = _was;
        }

        private static void Aim(View view, Vector3 eye)
        {
            view.NextX = Mathf.Round(eye.x / Snap) * Snap;
            view.NextZ = Mathf.Round(eye.z / Snap) * Snap;
        }

        // All it needs is read here, on the main thread.
        private static Action Job(View view, Camera camera, double dry, double time)
        {
            var waves = WaveField.Shape;
            float cx = view.NextX, cz = view.NextZ;
            var eye = camera.transform.position;
            // Before the first note, the fog as it is now.
            if (!Fogs.TryGetValue(camera.GetInstanceID(), out var fog)) fog = Fog();
            view.NextLevel = (float)Sea.Level;
            var look = new WaveLook
            {
                People = view.People, PeopleCount = Gather(view.People, eye), Bare = _uploaded <= FaceAt,
                Level = Sea.Level, Surge = Sea.Surging, H = waves.Height, Night = Daylight.NightShare(), Ripples = Tuning.WaveRipples, Foam = Tuning.WaveFoam, Dark = Tuning.WaveDark, Keep = Kept(),
                Focal = camera.pixelHeight / (2 * Math.Tan(camera.fieldOfView * Math.PI / 360)),
                Dt = Mathf.Min(LongestGap, (float)Sea.PictureTime - view.Filled), Eye = new V3(eye.x, eye.y - Sea.Level, eye.z), Dry = dry, Fog = fog,
            };
            view.Filled = (float)Sea.PictureTime;
            return () =>
            {
                try
                {
                    // The strip first: the sheet hides by what it covers.
                    FillFront(view.Front, waves, cx, cz, time, look);
                    if (look.Surge != null) look.Strip = view.Front.Strip;
                    var clock = Stopwatch.StartNew();
                    var sheet = view.Sheet;
                    WaveGrid.Fill(sheet, waves, cx, cz, time, look);
                    // On a worker: no Unity constructors, on Game Pass they are native calls and this thread isn't attached.
                    float[] p = sheet.Positions, n = sheet.Normals, uv = sheet.Uv;
                    byte[] c = sheet.Colours;
                    for (int i = 0; i < WaveGrid.Points; i++)
                    {
                        view.Vertices[i] = new Vector3 { x = p[i * 3], y = p[i * 3 + 1], z = p[i * 3 + 2] };
                        view.Normals[i] = new Vector3 { x = n[i * 3], y = n[i * 3 + 1], z = n[i * 3 + 2] };
                        view.Uv[i] = new Vector2 { x = uv[i * 2], y = uv[i * 2 + 1] };
                        view.Colours[i] = new Color32 { r = c[i * 4], g = c[i * 4 + 1], b = c[i * 4 + 2], a = c[i * 4 + 3] };
                    }
                    var dim = (byte)(255 * (1 - 0.75 * look.Night) + 0.5);
                    view.Relaid = sheet.Relaid;
                    for (int q = 0; q < 4; q++)
                    {
                        var layer = view.Layers[q];
                        var points = WaveGrid.Layers[q].Points;
                        byte[] opacity = sheet.Alpha[q];
                        float[] laid = sheet.Uv4[q];
                        for (int i = 0; i < points.Length; i++)
                        {
                            int at = points[i];
                            layer.Vertices[i] = view.Vertices[at];
                            layer.Colours[i] = new Color32 { r = dim, g = dim, b = dim, a = opacity[at] };
                            if (sheet.Relaid) layer.Uv[i] = new Vector2 { x = laid[at * 2], y = laid[at * 2 + 1] };
                        }
                    }
                    view.Ms = clock.Elapsed.TotalMilliseconds;
                }
                catch (Exception e) { view.Error = e; }
                view.Done = true;
            };
        }

        // Who a surge's lip folds into foam for: this camera, the players and the held boats. On the main thread.
        private static int Gather(V3[] into, Vector3 eye)
        {
            var surge = Sea.Surging;
            if (surge == null || !(surge.Left > 0)) return 0;
            int count = 0;
            into[count++] = new V3(eye.x, eye.y, eye.z);
            foreach (var player in Net.LocalPlayers)
            {
                var controller = ModInterop.As<PlayerController>(player.GameController);
                var character = controller != null ? controller.GetPlayerCharacter() : null;
                if (!character || count >= into.Length) continue;
                var at = character.GetPlayerPosition();
                into[count++] = new V3(at.x, at.y, at.z);
            }
            foreach (var boat in WaveBoats.All)
            {
                if (!boat.Vehicle || !boat.Body || count >= into.Length) continue;
                var at = boat.Body.transform.position;
                into[count++] = new V3(at.x, at.y, at.z);
            }
            return count;
        }

        // The sea's pictures take seconds, so a worker makes them.
        private static void Pictures()
        {
            if (_drawingPictures) return;
            _drawingPictures = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    Paint(LinesAt, WavePictures.FoamLines());
                    Paint(StreaksAt, WavePictures.Streaks());
                    Paint(BreakerAt, WavePictures.Breaker());
                    Paint(FootAt, WavePictures.Foot());
                    Paint(FaceAt, WavePictures.Face());
                    for (int set = 0; set < 2; set++)
                    {
                        var ripples = new WavePictures.Ripples(set);
                        for (int frame = 0; frame < WavePictures.RippleFrames; frame++)
                            Paint(RipplesAt + set * WavePictures.RippleFrames + frame, ripples.Picture(frame));
                    }
                }
                catch (Exception e) { _pictureError = e; }
            });
        }

        // In the order of the slots.
        private static void Paint(int slot, byte[] bytes)
        {
            // On a worker: no Unity constructors, on Game Pass they are native calls and this thread isn't attached.
            var pixels = new Color32[bytes.Length / 4];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32 { r = bytes[i * 4], g = bytes[i * 4 + 1], b = bytes[i * 4 + 2], a = bytes[i * 4 + 3] };
            Pixels[slot] = pixels;
            _painted = slot + 1;
        }

        // The next picture that is ready, as a texture: one a frame, whatever the number of cameras.
        private static void Upload()
        {
            if (_pictureError != null)
            {
                WeatherModule.Write.LogWarning("waves: a sea picture failed, so some ripples or foam lines are missing: " + _pictureError);
                _pictureError = null;
            }
            int slot = _uploaded;
            if (!_lace || slot >= _painted || _uploadedIn == Time.frameCount) return;
            _uploadedIn = Time.frameCount;
            long from = Stopwatch.GetTimestamp();
            bool ripple = slot >= RipplesAt;
            bool foam = slot >= BreakerAt && !ripple;
            int size = ripple ? WavePictures.RippleSize : WavePictures.Size, high = foam ? WavePictures.FoamHigh : size;
            var texture = new Texture2D(size, high, TextureFormat.RGBA32, true)
            { hideFlags = HideFlags.DontUnloadUnusedAsset, wrapMode = TextureWrapMode.Repeat };
            // A surge's foam repeats along the wave only, the streaks up its face too.
            if (foam && slot != FaceAt) texture.wrapModeV = TextureWrapMode.Clamp;
            try { Sharpen(texture); }
            catch (Exception e)
            {
                if (slot == LinesAt) WeatherModule.Write.LogInfo("waves: the sea's pictures blur at a flat angle: " + e.Message);
            }
            texture.SetPixels32(Pixels[slot]);
            // A quarter of the memory for the many ripple pictures.
            long bytes = (long)size * high * 4 * 4 / 3;
            if (ripple)
            {
                texture.Apply(true, false);
                long before = Stopwatch.GetTimestamp();
                try
                {
                    Squeeze(texture);
                    bytes /= 4;
                }
                catch (Exception e)
                {
                    if (slot == RipplesAt) WeatherModule.Write.LogInfo("waves: the ripples stay uncompressed: " + e.Message);
                }
                CompressMost = Math.Max(CompressMost, (Stopwatch.GetTimestamp() - before) * 1000.0 / Stopwatch.Frequency);
                texture.Apply(false, true);
            }
            else texture.Apply(true, true);
            Textures[slot] = texture;
            Pixels[slot] = null;
            _uploaded = slot + 1;
            PictureBytes += bytes;
            if (slot == LinesAt)
            {
                _lace.mainTexture = texture;
                _linesSince = Time.unscaledTime;
            }
            if (slot == StreaksAt)
            {
                _streaks.mainTexture = texture;
                _streaksSince = Time.unscaledTime;
            }
            Dress();
            if (_uploaded == PictureCount) _ripplesSince = Time.unscaledTime;
            double ms = (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency;
            PictureMs += ms;
            PictureMost = Math.Max(PictureMost, ms);
        }

        // Out of line: a game may lack one of the setters.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Sharpen(Texture2D texture)
        {
            texture.filterMode = FilterMode.Trilinear;
            texture.anisoLevel = 8;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Squeeze(Texture2D texture) => texture.Compress(false);
    }
}
