using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Disasters.Goo
{
    /// <summary>Our engines' green paint and their plates (plan-goo-trucks 3.4): one texture and one material each a
    /// world, shared, made a slice a frame.</summary>
    internal static class TruckPaint
    {
        private const string Shader = "WobblyLife/Default/WobblyDiffuseTexture", MainTexture = "_MainTexture", Atlas = "FireTruck";
        private const int PixelsAFrame = 65536, PlateWide = 256, PlateHigh = 128, RowsAFrame = 32;

        private enum State { Idle, Read, Waiting, Plain, Swap, Build, Plate, Ready }

        private static State _state;
        private static Material _source, _green, _plate;
        private static Texture _from;
        private static Texture2D _greenTexture, _plateTexture;
        private static Mesh _quad;
        private static byte[] _bytes, _plateBytes;
        private static Color32[] _pixels;
        private static int _width, _height, _done, _generation;
        private static float _asked;
        private static bool _signBroken, _signLogged;
        private static readonly List<GameObject> Waiting = new List<GameObject>();

        internal static bool Broken { get; private set; }
        internal static bool Ready => _state == State.Ready;
        internal static Material Green => _green;
        // For the self-test.
        internal static double WorstMs { get; private set; }
        internal static bool Async { get; private set; }
        internal static int Swapped { get; private set; }

        private static void Break(string why)
        {
            if (Broken) return;
            Broken = true;
            Waiting.Clear();
            Plugin.Write.LogWarning("the goo's trucks can't be painted green here: " + why);
        }

        /// <summary>Takes the first engine's body material as the one to repaint.</summary>
        internal static void Learn(GameObject engine)
        {
            if (Broken || _state != State.Idle) return;
            var found = new List<string>();
            foreach (var r in engine.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (!m) continue;
                    if (Body(m))
                    {
                        _source = m;
                        _from = m.GetTexture(MainTexture);
                        _width = _from.width;
                        _height = _from.height;
                        _done = 0;
                        _state = State.Read;
                        return;
                    }
                    found.Add(m.shader.name);
                }
            }
            Break("no body material, shaders found: " + string.Join(", ", new HashSet<string>(found)));
        }

        private static bool Body(Material m)
        {
            if (m.shader.name != Shader) return false;
            var texture = m.GetTexture(MainTexture);
            return texture && texture.name == Atlas;
        }

        /// <summary>Paints it now, or as soon as the paint is there. How many materials were swapped.</summary>
        internal static int Apply(GameObject engine)
        {
            if (Broken) return 0;
            if (!Ready)
            {
                Waiting.Add(engine);
                return 0;
            }
            int swapped = 0;
            foreach (var r in engine.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == "Brake_Lights" || r.name == "Head_Lights" || r.name == "Reverse_Lights") continue;
                var materials = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (!materials[i] || !Body(materials[i])) continue;
                    materials[i] = _green;
                    changed = true;
                    swapped++;
                }
                if (changed) r.sharedMaterials = materials;
            }
            Swapped = swapped;
            if (!_signBroken)
                try { Plates(engine); }
                catch (Exception e)
                {
                    _signBroken = true;
                    Plugin.Write.LogWarning("the goo's trucks get no plate: " + e);
                }
            return swapped;
        }

        /// <summary>One slice of the work a frame.</summary>
        internal static void Step()
        {
            if (Broken || _state == State.Idle || _state == State.Ready) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { Slice(); }
            catch (Exception e) { Break(e.ToString()); }
            WorstMs = Math.Max(WorstMs, clock.Elapsed.TotalMilliseconds);
        }

        private static void Slice()
        {
            switch (_state)
            {
                case State.Read:
                    try { _state = Request() ? State.Waiting : State.Plain; }
                    catch (Exception) { _state = State.Plain; }
                    break;
                case State.Waiting:
                    // An answer that never comes.
                    if (Time.unscaledTime - _asked > 5f)
                    {
                        _generation++;
                        _state = State.Plain;
                    }
                    break;
                case State.Plain:
                    Read();
                    _state = State.Swap;
                    break;
                case State.Swap:
                    if (_pixels == null) _pixels = new Color32[_width * _height];
                    TruckRules.SwapRedGreen(_bytes, _done, PixelsAFrame);
                    int end = Math.Min(_pixels.Length, _done + PixelsAFrame);
                    for (int i = _done; i < end; i++) _pixels[i] = new Color32(_bytes[4 * i], _bytes[4 * i + 1], _bytes[4 * i + 2], _bytes[4 * i + 3]);
                    _done = end;
                    if (_done >= _pixels.Length) _state = State.Build;
                    break;
                case State.Build:
                    _greenTexture = new Texture2D(_width, _height, TextureFormat.RGBA32, true)
                    {
                        hideFlags = HideFlags.DontUnloadUnusedAsset, filterMode = _from.filterMode, wrapMode = _from.wrapMode, anisoLevel = _from.anisoLevel,
                    };
                    _greenTexture.SetPixels32(_pixels);
                    _greenTexture.Apply(true);
                    _green = new Material(_source) { hideFlags = HideFlags.DontUnloadUnusedAsset };
                    _green.SetTexture(MainTexture, _greenTexture);
                    _bytes = null;
                    _pixels = null;
                    _done = 0;
                    _state = State.Plate;
                    break;
                case State.Plate:
                    Plate();
                    break;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Request()
        {
            if (!SystemInfo.supportsAsyncGPUReadback) return false;
            var target = RenderTexture.GetTemporary(_width, _height, 0, RenderTextureFormat.ARGB32);
            int generation = _generation;
            try
            {
                Graphics.Blit(_from, target);
                Action<AsyncGPUReadbackRequest> answer = request => Answer(request, target, generation);
                AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32, answer);
            }
            catch (Exception)
            {
                RenderTexture.ReleaseTemporary(target);
                throw;
            }
            _asked = Time.unscaledTime;
            return true;
        }

        // Called by the game: nothing may be thrown back into it.
        private static void Answer(AsyncGPUReadbackRequest request, RenderTexture target, int generation)
        {
            try
            {
                if (generation == _generation && _state == State.Waiting)
                {
                    _state = State.Plain;
                    if (!request.hasError)
                    {
                        Copy(request);
                        Async = true;
                        _state = State.Swap;
                    }
                }
            }
            catch (Exception e) { Plugin.Write.LogInfo("the goo's truck paint is read the plain way: " + e.Message); }
            finally { RenderTexture.ReleaseTemporary(target); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Copy(AsyncGPUReadbackRequest request)
        {
            _bytes = request.GetData<byte>().ToArray();
        }

        // Once a world, about 10 ms.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Read()
        {
            var target = RenderTexture.GetTemporary(_width, _height, 0, RenderTextureFormat.ARGB32);
            var active = RenderTexture.active;
            var copy = new Texture2D(_width, _height, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(_from, target);
                RenderTexture.active = target;
                copy.ReadPixels(new Rect(0, 0, _width, _height), 0, 0);
                _bytes = copy.GetRawTextureData();
                Async = false;
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(copy);
            }
        }

        private static void Plate()
        {
            if (_plateBytes == null) _plateBytes = new byte[PlateWide * PlateHigh * 4];
            TruckRules.Sign(PlateWide, PlateHigh, _done, RowsAFrame, _plateBytes);
            _done += RowsAFrame;
            if (_done < PlateHigh) return;
            try
            {
                var pixels = new Color32[PlateWide * PlateHigh];
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = new Color32(_plateBytes[4 * i], _plateBytes[4 * i + 1], _plateBytes[4 * i + 2], _plateBytes[4 * i + 3]);
                _plateTexture = new Texture2D(PlateWide, PlateHigh, TextureFormat.RGBA32, true)
                {
                    hideFlags = HideFlags.DontUnloadUnusedAsset, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                };
                _plateTexture.SetPixels32(pixels);
                _plateTexture.Apply(true);
                _plate = new Material(_source) { hideFlags = HideFlags.DontUnloadUnusedAsset };
                _plate.SetTexture(MainTexture, _plateTexture);
                _quad = Quad((float)TruckRules.SignWide, (float)TruckRules.SignHigh);
            }
            catch (Exception e)
            {
                _signBroken = true;
                Plugin.Write.LogWarning("the goo's trucks get no plate: " + e);
            }
            _plateBytes = null;
            _state = State.Ready;
            foreach (var engine in Waiting)
                if (engine) Apply(engine);
            Waiting.Clear();
        }

        // Faces +z; its picture reads left to right for one who looks at that face.
        private static Mesh Quad(float wide, float high)
        {
            float x = wide / 2f, y = high / 2f;
            var mesh = new Mesh { name = "Disasters goo sign", hideFlags = HideFlags.DontUnloadUnusedAsset };
            mesh.vertices = new[] { new Vector3(x, -y, 0f), new Vector3(x, y, 0f), new Vector3(-x, y, 0f), new Vector3(-x, -y, 0f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            mesh.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            return mesh;
        }

        private static void Plates(GameObject engine)
        {
            MeshFilter body = null;
            float largest = -1f;
            foreach (var filter in engine.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!renderer || !filter.sharedMesh) continue;
                if (renderer.name == "Truck.001") { body = filter; break; }
                float size = renderer.bounds.size.sqrMagnitude;
                if (size > largest) { largest = size; body = filter; }
            }
            if (!body) throw new InvalidOperationException("the engine has no body mesh");

            // The body's bounds in the engine's frame.
            var root = engine.transform;
            var mesh = body.sharedMesh.bounds;
            Vector3 least = Vector3.one * float.MaxValue, most = Vector3.one * float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var corner = mesh.center + Vector3.Scale(mesh.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                var at = root.InverseTransformPoint(body.transform.TransformPoint(corner));
                least = Vector3.Min(least, at);
                most = Vector3.Max(most, at);
            }
            var centre = (least + most) / 2f;
            var colliders = engine.GetComponentsInChildren<Collider>();
            float height = least.y + (float)TruckRules.SignUp * (most.y - least.y);
            for (int s = -1; s <= 1; s += 2)
            {
                var outward = root.TransformDirection(Vector3.right * s);
                var local = new Vector3(centre.x + s * 4f, height, centre.z + (float)TruckRules.SignAlong);
                var ray = new Ray(root.TransformPoint(local), -outward);
                float nearest = float.MaxValue;
                Vector3 place = default;
                string on = null;
                foreach (var collider in colliders)
                {
                    if (!collider.enabled || collider.isTrigger || !collider.Raycast(ray, out var hit, 5f) || hit.distance >= nearest
                        || Vector3.Angle(hit.normal, outward) > 20f) continue;
                    nearest = hit.distance;
                    place = hit.point;
                    on = collider.name;
                }
                if (on == null)
                {
                    local.x = s > 0 ? most.x : least.x;
                    place = root.TransformPoint(local);
                }
                var sign = new GameObject("Disasters goo sign") { layer = body.gameObject.layer };
                sign.transform.SetPositionAndRotation(place + outward * 0.03f, Quaternion.LookRotation(outward, root.up));
                sign.transform.SetParent(body.transform, true);
                ModInterop.AddComponent<MeshFilter>(sign).sharedMesh = _quad;
                var drawn = ModInterop.AddComponent<MeshRenderer>(sign);
                drawn.sharedMaterial = _plate;
                drawn.shadowCastingMode = ShadowCastingMode.Off;
                if (!_signLogged)
                    Plugin.Write.LogInfo($"goo truck plate, side {s}: " + (on == null ? "on the body's bounds" : $"on '{on}' at {nearest:F2} m"));
            }
            _signLogged = true;
        }

        /// <summary>The world is going.</summary>
        internal static void Forget()
        {
            if (_green) Object.Destroy(_green);
            if (_greenTexture) Object.Destroy(_greenTexture);
            if (_plate) Object.Destroy(_plate);
            if (_plateTexture) Object.Destroy(_plateTexture);
            if (_quad) Object.Destroy(_quad);
            _green = _plate = _source = null;
            _greenTexture = _plateTexture = null;
            _quad = null;
            _from = null;
            _bytes = _plateBytes = null;
            _pixels = null;
            _generation++;
            _state = State.Idle;
            _signBroken = _signLogged = false;
            Broken = false;
            WorstMs = 0;
            Waiting.Clear();
        }
    }
}
