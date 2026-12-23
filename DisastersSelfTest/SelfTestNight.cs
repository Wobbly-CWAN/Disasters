// Slice 6 in the game (Mode = night): B39 fog per camera, and no brown air, B40 everything back, B41 the funnel against a night
// storm's sky, B42 nothing indoors, and the sheet (day, night, night storm at 60, 120 and 200 m, plus the foot). It
// cleans up after itself, so a run of everything can call NightSection.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        // The game's clock: 0 is 6:00, 90 noon, 180 18:00, 270 midnight.
        private const float DayTime = 90f, NightTime = 250f;
        private ModCameraHook _seeBefore, _seeAfter;

        private struct Seen
        {
            internal float GameEnd, End;
            internal Color GameColour, Colour;
        }

        private readonly Dictionary<int, Seen> _seen = new Dictionary<int, Seen>();

        // What each camera draws with, before and after the mod's fog hook (order 20).
        private void Watch()
        {
            _seen.Clear();
            _seeBefore = ModCameras.OnBeforeRender(this, "see fog before", c =>
            {
                _seen.TryGetValue(c.LocalPlayerId, out var s);
                s.GameEnd = RenderSettings.fogEndDistance;
                s.GameColour = RenderSettings.fogColor;
                _seen[c.LocalPlayerId] = s;
            }, 19);
            _seeAfter = ModCameras.OnBeforeRender(this, "see fog after", c =>
            {
                _seen.TryGetValue(c.LocalPlayerId, out var s);
                s.End = RenderSettings.fogEndDistance;
                s.Colour = RenderSettings.fogColor;
                _seen[c.LocalPlayerId] = s;
            }, 21);
        }

        private static float Apart(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);

        private static void Teleport(PlayerCharacter character, Vector3 to) =>
            character.SetPlayerPositionAndRotation(to + Vector3.up * 1.5f, character.GetPlayerRotation(), true);

        private static Vector3 OnGround(Vector3 at)
        {
            if (Ground.Terrain(at.x, at.z, out var h)) at.y = Mathf.Max((float)h, 6.5f);
            return at;
        }

        private static float WeightOn(ModCamera camera)
        {
            // The volume's own component holds the weight that is drawn with.
            var volume = ModInterop.As<PostProcessVolume>(NearView.StormVolume?.For(camera));
            return volume != null ? volume.weight : 0f;
        }

        private IEnumerator NightSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("B39 the weathers can be read", w != null);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            HookLog(null);
            Watch();
            try
            {
                _view = Flat(ClearYaw(home, 100f));
                _stage = OnGround(home + _view * 100f);
                w.Set(w.Storm);
                yield return SetTimeAndWait(NightTime);
                yield return Wait(8f);
                yield return Guard("B39 per camera", PerCamera(home), 90f);
                yield return Guard("B40 everything back", Back(home), 60f);
                yield return Guard("B41 funnel against the sky", Against(), 90f);
                yield return Guard("sheet", NightSheet(w), 300f);
                yield return Guard("B42 indoors", Indoors(), 120f);
                Check("B39 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                _seeBefore?.Dispose();
                _seeAfter?.Dispose();
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        private IEnumerator PerCamera(Vector3 home)
        {
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            if (join.Ok) yield return WaitFor(() => ModCameras.All.Count == 2, 10f);
            Check("B39 two cameras", join.Ok && ModCameras.All.Count == 2, join.Detail ?? $"{ModCameras.All.Count}");
            if (!join.Ok) yield break;
            yield return Wait(3f);
            // One 40 m from a 45 m tornado, one far outside its reach.
            Teleport(Character(), OnGround(_stage - _view * 40f));
            Teleport(Character(1), OnGround(_stage - _view * 350f));
            yield return Wait(5f);
            // A roof keeps the fog away by rule: turn the stage until the near player is in the open.
            for (int turn = 1; turn < 12 && Ground.RoofRays(Hip() + Vector3.up, Character().transform) > 0; turn++)
            {
                _view = Quaternion.Euler(0, 30, 0) * _view;
                _stage = OnGround(home + _view * 100f);
                Teleport(Character(), OnGround(_stage - _view * 40f));
                Teleport(Character(1), OnGround(_stage - _view * 350f));
                yield return Wait(5f);
            }
            int rays = Ground.RoofRays(Hip() + Vector3.up, Character().transform);
            Check("B39 the near player stands in the open", rays == 0, $"{rays} roof rays at {Hip()}");
            Engine.Start(Standing(TornadoKind.Normal, 45), 45);
            yield return Wait(4f);
            var near = CameraOf(0);
            var far = CameraOf(1);
            _seen.TryGetValue(0, out var a);
            _seen.TryGetValue(1, out var b);
            Info($"DATA B39 near end {a.GameEnd:F0}->{a.End:F0} colour {Apart(a.Colour, a.GameColour):F3} weight {WeightOn(near):F2}; " +
                 $"far end {b.GameEnd:F0}->{b.End:F0} colour {Apart(b.Colour, b.GameColour):F3} weight {WeightOn(far):F2}");
            if (near.InAmbientTrigger || far.InAmbientTrigger) Skip("B39", "a camera is indoors");
            else
            {
                // The air near a tornado is the weather's own: only the fog's end moves, and only outward.
                Check("B39 the near view keeps the game's fog colour", Apart(a.Colour, a.GameColour) < 0.005f && a.End >= a.GameEnd, $"end {a.End:F0}");
                Check("B39 so does the far view", Apart(b.Colour, b.GameColour) < 0.005f && b.End >= b.GameEnd, $"end {b.End:F0}");
                Check("B39 both are equally dark", Mathf.Abs(WeightOn(near) - WeightOn(far)) < 0.02f, $"{WeightOn(near):F2} and {WeightOn(far):F2}");
            }
            yield return Shot("night-split");
            Engine.End();
            NearView.End();
            yield return DropJoinedPlayers();
        }

        private IEnumerator Back(Vector3 home)
        {
            Teleport(Character(), OnGround(_stage - _view * 40f));
            yield return Wait(4f);
            _seen.TryGetValue(0, out var before);
            Engine.Start(Standing(TornadoKind.Normal, 45), 45);
            yield return Wait(4f);
            Engine.StopAll();
            yield return Gone();
            yield return Wait(4f);
            _seen.TryGetValue(0, out var after);
            Check("B40 the hooks and volumes are gone", !NearView.Active && NearView.StormVolume == null);
            Check("B40 the fog is the game's again", Mathf.Abs(after.End - after.GameEnd) < 0.01f && Apart(after.Colour, after.GameColour) < 0.005f
                && Mathf.Abs(after.End - before.End) < 15f, $"end {before.End:F0} before, {after.End:F0} after");
        }

        // The funnel's colour against the sky beside it, in one picture with nothing hidden.
        private IEnumerator Against()
        {
            foreach (float distance in new[] { 100f, 200f })
            {
                Teleport(Character(), OnGround(_stage - _view * distance));
                yield return Eye(distance, 45f);
                Engine.Start(Standing(TornadoKind.Normal, 45), 45);
                yield return Wait(4f);
                var live = Engine.Vortexes.FirstOrDefault();
                if (live?.View == null) { Check($"B41 {distance:F0} m: there is a funnel", false); Engine.End(); continue; }
                var pictures = new List<Color32[]>();
                yield return Screen32(pictures);
                yield return Shot($"b41-night-storm-{distance:F0}");
                var camera = CameraOf(0).Camera;
                var life = live.Vortex.Life;
                var foot = live.Vortex.Foot;
                float h = (float)life.Height;
                var right = camera.transform.right;
                right.y = 0f;
                right.Normalize();
                List<Color32> funnel = new List<Color32>(), left = new List<Color32>(), other = new List<Color32>();
                foreach (float share in new[] { 0.45f, 0.55f, 0.65f })
                {
                    var axis = foot + Vector3.up * (share * h);
                    float radius = (float)(life.Width * h * FlyingPlan.Funnel(share));
                    var middle = camera.WorldToScreenPoint(axis);
                    // Half the funnel's radius to each side.
                    float half = Mathf.Abs(camera.WorldToScreenPoint(axis + right * (0.5f * radius)).x - middle.x);
                    Patch(pictures[0], middle, half, funnel);
                    Patch(pictures[0], camera.WorldToScreenPoint(axis - right * (1.3f * h)), half, left);
                    Patch(pictures[0], camera.WorldToScreenPoint(axis + right * (1.3f * h)), half, other);
                }
                if (funnel.Count == 0 || left.Count == 0 || other.Count == 0)
                    Check($"B41 {distance:F0} m: the funnel and both sky sides are in the picture", false,
                        $"{funnel.Count}, {left.Count} and {other.Count} pixels");
                else
                {
                    Color32 f = Median(funnel), l = Median(left), r = Median(other);
                    double dr = f.r - (l.r + r.r) / 2.0, dg = f.g - (l.g + r.g) / 2.0, db = f.b - (l.b + r.b) / 2.0;
                    double difference = Math.Sqrt(dr * dr + dg * dg + db * db);
                    Info($"DATA B41 {distance:F0} m funnel={f.r},{f.g},{f.b} skyLeft={l.r},{l.g},{l.b} skyRight={r.r},{r.g},{r.b} " +
                         $"distance={difference:F1} pixels={funnel.Count}");
                    Check($"B41 {distance:F0} m: the funnel's colour is 25 from the sky's", difference >= 25, $"{difference:F1}");
                }
                Engine.End();
                NearView.End();
            }
        }

        // The pixels of a square round a screen point, those on the screen.
        private static void Patch(Color32[] picture, Vector3 centre, float half, List<Color32> into)
        {
            if (centre.z <= 0f) return;
            int width = Screen.width, reach = Mathf.Max(1, Mathf.RoundToInt(half));
            for (int y = (int)centre.y - reach; y <= (int)centre.y + reach; y++)
                for (int x = (int)centre.x - reach; x <= (int)centre.x + reach; x++)
                    if (x >= 0 && x < width && y >= 0 && y < Screen.height)
                        into.Add(picture[y * width + x]);
        }

        // Each channel's own median.
        private static Color32 Median(List<Color32> pixels)
        {
            byte Middle(Func<Color32, byte> channel) => pixels.Select(channel).OrderBy(v => v).ElementAt(pixels.Count / 2);
            return new Color32(Middle(c => c.r), Middle(c => c.g), Middle(c => c.b), 255);
        }

        private IEnumerator NightSheet(Weathers w)
        {
            foreach (var (name, time, weather) in new[] { ("day", DayTime, w.Calm), ("night", NightTime, w.Calm), ("night-storm", NightTime, w.Storm) })
            {
                w.Set(weather);
                yield return SetTimeAndWait(time);
                yield return Wait(8f);
                foreach (float distance in new[] { 60f, 120f, 200f, 15f })
                {
                    Teleport(Character(), OnGround(_stage - _view * distance));
                    yield return Eye(distance, 45f);
                    Engine.Start(Standing(TornadoKind.Normal, 45), 45);
                    yield return Wait(4f);
                    yield return Shot(distance < 20f ? $"slice6-{name}-foot" : $"slice6-{name}-{distance:F0}");
                    Engine.End();
                    NearView.End();
                    yield return Frames(3);
                }
            }
        }

        private IEnumerator Indoors()
        {
            Unpin();
            var character = Character();
            var camera = CameraOf(0);
            var from = character.GetPlayerPosition();
            var triggers = Object.FindObjectsOfType<AmbientTrigger>()
                .Select(t => t.GetComponent<Collider>()).Where(c => c)
                .OrderBy(c => (c.bounds.center - from).sqrMagnitude).Take(8).ToList();
            bool inside = false;
            Collider found = null;
            foreach (var trigger in triggers)
            {
                found = trigger;
                Teleport(character, trigger.bounds.center);
                yield return Wait(4f);
                if (inside = camera.InAmbientTrigger) break;
            }
            if (!inside) { Skip("B42 in a house", $"no interior found among {triggers.Count}"); yield break; }
            _stage = OnGround(character.GetPlayerPosition() + Vector3.forward * 40f);
            Engine.Start(Standing(TornadoKind.Normal, 45), 45);
            yield return Wait(4f);
            _seen.TryGetValue(0, out var s);
            // Only a place with its own fog stops the fog being pushed out; a box for the light alone lets a tornado show outside.
            var ambient = found.GetComponentInParent<AmbientTrigger>();
            bool own = ambient.IsOverrideFogDistance() || ambient.IsOverrideFogColor();
            Info($"DATA B42 the place sets its own fog: {own}");
            Check("B42 in a house: its own fog is left, and no tint or shake",
                Apart(s.Colour, s.GameColour) < 0.005f && (own ? Mathf.Abs(s.End - s.GameEnd) < 0.01f : s.End >= s.GameEnd) && WeightOn(camera) == 0f,
                $"end {s.End:F0}, weight {WeightOn(camera):F2}");
            Engine.End();
            NearView.End();
        }
    }
}
