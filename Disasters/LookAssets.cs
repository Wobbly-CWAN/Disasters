using System;
using System.Collections;
using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Disasters
{
    /// <summary>What it takes to draw one prop: no prefab is ever instantiated.</summary>
    internal sealed class PropModel
    {
        internal Mesh Mesh;
        internal Material[] Materials;
        internal Quaternion Rotation;
        internal Vector3 Scale, Centre;
    }

    /// <summary>How the game's own particle system draws its puffs, for ours to copy.</summary>
    internal sealed class PuffLook
    {
        internal Material Material;
        internal ParticleSystemRenderMode Mode;
        internal Mesh Mesh;
        internal bool Sheet;
        internal int TilesX, TilesY;
        /// <summary>Alpha is all or nothing, so it fades by size.</summary>
        internal bool Cutout;
    }

    /// <summary>The borrowed meshes and materials for the flying props and the sky, loaded once and kept for the process.
    /// Nothing here may end a tornado: a piece that doesn't load is left out and logged once.</summary>
    internal static class LookAssets
    {
        private const string CloudsGuid = "a7553678a49bab942b078b6653d297c6", FormingGuid = "7e1d721a3d1b64d4c99335924bef9395";
        private const float Limit = 30f;

        /// <summary>Test only: "props", "cloud" or "puff" act as not loaded.</summary>
        internal static readonly HashSet<string> Refused = new HashSet<string>();

        private static IEnumerator _loading;
        private static readonly PropModel[] Models = new PropModel[PropKind.All.Length];
        private static readonly List<AsyncOperationHandle<GameObject>> Handles = new List<AsyncOperationHandle<GameObject>>();
        private static PuffLook _cloud, _puff;

        internal static bool Done { get; private set; }
        internal static PuffLook Cloud => Refused.Contains("cloud") ? Puff : _cloud ?? Puff;
        internal static PuffLook Puff => Refused.Contains("puff") ? null : _puff;

        private const string PuffTexture = "_ParticleBillboardReplacement";
        private const int Side = 64;
        private static PuffLook _dust;
        private static bool _noDust;

        /// <summary>A soft see-through patch for dust: the game's own blended puff with our picture on it, so it is unlit and
        /// takes the fog as the clouds do. Null when it can't be made.</summary>
        internal static PuffLook Dust
        {
            get
            {
                if (_dust != null || _noDust || !Done) return _dust;
                try { _dust = SoftDust(); }
                catch (Exception e) { Plugin.Write.LogError($"The soft dust can't be made: {e}"); }
                _noDust = _dust == null;
                return _dust;
            }
        }

        private static PuffLook SoftDust()
        {
            var texture = new Texture2D(Side, Side, TextureFormat.RGBA32, true) { hideFlags = HideFlags.DontUnloadUnusedAsset, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[Side * Side];
            for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                    pixels[y * Side + x] = new Color32(255, 255, 255, (byte)(255 * DustField.Shape((x + 0.5) * 2 / Side - 1, (y + 0.5) * 2 / Side - 1)));
            texture.SetPixels32(pixels);
            texture.Apply(true);
            Material material;
            if (_cloud != null && _cloud.Material.HasProperty(PuffTexture))
            {
                material = new Material(_cloud.Material);
                material.SetTexture(PuffTexture, texture);
                // Every lamp nearby would draw them all once more, and add nothing.
                material.SetShaderPassEnabled("ForwardAdd", false);
            }
            else
            {
                var shader = Shader.Find("Sprites/Default");
                if (!shader) { Plugin.Write.LogWarning("no soft dust: neither shader is there"); return null; }
                material = new Material(shader) { mainTexture = texture };
            }
            material.hideFlags = HideFlags.DontUnloadUnusedAsset;
            Plugin.Write.LogInfo($"soft dust: shader '{material.shader.name}', queue {material.renderQueue}");
            return new PuffLook { Material = material, Mode = ParticleSystemRenderMode.Billboard };
        }

        internal static PropModel Prop(int kind) => Refused.Contains("props") ? null : Models[kind];

        internal static bool[] LoadedProps()
        {
            var loaded = new bool[Models.Length];
            for (int i = 0; i < loaded.Length; i++) loaded[i] = Prop(i) != null;
            return loaded;
        }

        internal static void Preload()
        {
            if (Done) return;
            try
            {
                if (_loading == null)
                {
                    if (!Settings.ActiveHere) return;
                    _loading = Load();
                }
                if (!_loading.MoveNext()) Done = true;
            }
            catch (Exception e)
            {
                Done = true;
                Plugin.Write.LogError($"Loading the tornado's props and puffs stopped: {e}");
            }
        }

        private static IEnumerator Load()
        {
            var clouds = new Request(CloudsGuid);
            while (!clouds.Done) yield return null;
            var forming = new Request(FormingGuid);
            while (!forming.Done) yield return null;
            try
            {
                // Clouds: a blended puff. Dust: a cut-out one.
                _cloud = Look(clouds, false) ?? Look(forming, false);
                _puff = Look(forming, true) ?? Look(clouds, true);
                if (_cloud == null) Plugin.Write.LogWarning("no cloud material: clouds use the cut-out puff, if there is one");
                if (_puff == null) Plugin.Write.LogWarning("no cut-out puff: no dust or debris");
                if (_cloud == null && _puff == null) Plugin.Write.LogWarning("neither puff material: no clouds");
            }
            catch (Exception e) { Plugin.Write.LogError($"The cloud and dust materials can't be used: {e}"); }

            for (int i = 0; i < PropKind.All.Length; i++)
            {
                var kind = PropKind.All[i];
                var request = new Request(kind.Guid);
                while (!request.Done) yield return null;
                try
                {
                    Models[i] = Read(request.Result);
                    if (Models[i] == null) Plugin.Write.LogWarning($"flying prop '{kind.Name}' is left out: {request.Error ?? "no mesh"}");
                }
                catch (Exception e) { Plugin.Write.LogWarning($"flying prop '{kind.Name}' is left out: {e.Message}"); }
            }
        }

        // One addressable prefab, given up on after the limit. It never throws.
        internal sealed class Request
        {
            private AsyncOperationHandle<GameObject> _handle;
            private readonly float _from;
            private bool _done;

            internal GameObject Result { get; private set; }
            internal string Error { get; private set; }

            internal Request(string guid)
            {
                _from = Time.realtimeSinceStartup;
                try
                {
                    _handle = Addressables.LoadAssetAsync<GameObject>(guid);
                    Handles.Add(_handle);
                }
                catch (Exception e) { Error = e.Message; _done = true; }
            }

            internal bool Done
            {
                get
                {
                    if (_done) return true;
                    try
                    {
                        if (_handle.IsDone)
                        {
                            var result = _handle.Status == AsyncOperationStatus.Succeeded ? _handle.Result : null;
                            if (result) Result = ModInterop.Keep(result);
                            else Error = "status " + _handle.Status;
                            _done = true;
                        }
                        else if (Time.realtimeSinceStartup - _from > Limit)
                        {
                            Error = $"not loaded after {Limit:F0} s";
                            _done = true;
                        }
                    }
                    catch (Exception e) { Error = e.Message; _done = true; }
                    return _done;
                }
            }
        }

        private static PropModel Read(GameObject prefab)
        {
            if (!prefab) return null;
            Mesh mesh = null;
            Renderer renderer = prefab.GetComponentInChildren<MeshRenderer>(true);
            if (renderer)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter) mesh = filter.sharedMesh;
            }
            if (!mesh)
            {
                // The cow: its rest pose, as a plain mesh.
                var skinned = prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (!skinned) return null;
                renderer = skinned;
                mesh = skinned.sharedMesh;
            }
            if (!mesh) return null;
            return new PropModel
            {
                Mesh = mesh,
                Materials = renderer.sharedMaterials,
                Rotation = renderer.transform.rotation,
                Scale = renderer.transform.lossyScale,
                Centre = mesh.bounds.center,
            };
        }

        private static bool Cutout(Material m) =>
            m.IsKeywordEnabled("_ALPHATEST_ON") || m.renderQueue >= 2400 && m.renderQueue < 3000 ||
            (m.shader && m.shader.name.IndexOf("cutout", StringComparison.OrdinalIgnoreCase) >= 0) ||
            m.name.IndexOf("cutout", StringComparison.OrdinalIgnoreCase) >= 0;

        private static PuffLook Look(Request request, bool cutout)
        {
            if (!request.Result)
            {
                Plugin.Write.LogWarning("a storm particle prefab didn't load: " + request.Error);
                return null;
            }
            foreach (var renderer in request.Result.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                var material = renderer.sharedMaterial;
                if (!material || Cutout(material) != cutout) continue;
                var look = new PuffLook
                {
                    Material = material,
                    Cutout = cutout,
                    Mode = renderer.renderMode,
                    Mesh = renderer.renderMode == ParticleSystemRenderMode.Mesh ? renderer.mesh : null,
                };
                var system = renderer.GetComponent<ParticleSystem>();
                if (system)
                {
                    var sheet = system.textureSheetAnimation;
                    look.Sheet = sheet.enabled;
                    look.TilesX = sheet.numTilesX;
                    look.TilesY = sheet.numTilesY;
                }
                Plugin.Write.LogInfo($"{(cutout ? "cut-out" : "blended")} puff: material '{material.name}', " +
                    $"shader '{(material.shader ? material.shader.name : "?")}', queue {material.renderQueue}, mode {look.Mode}");
                return look;
            }
            return null;
        }
    }
}
