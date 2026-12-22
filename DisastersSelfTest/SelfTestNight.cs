// Slice 6 in the game (Mode = night): B39 fog and tint per camera, B40 everything back, B41 the funnel against a night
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
        private const float DayTime = 180f, NightTime = 0f;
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
            var volume = ModInterop.As<PostProcessVolume>(NearView.Volume?.For(camera));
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
                Check("B39 the near view gets brown fog and the tint", Apart(a.Colour, a.GameColour) > 0.02f && a.End < a.GameEnd && WeightOn(near) > 0.1f,
                    $"end {a.End:F0}, weight {WeightOn(near):F2}");
                Check("B39 the far view gets neither", Apart(b.Colour, b.GameColour) < 0.01f && b.End >= b.GameEnd && WeightOn(far) == 0f,
                    $"end {b.End:F0}, weight {WeightOn(far):F2}");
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
            Check("B40 the hooks and volumes are gone", !NearView.Active && NearView.Volume == null);
            Check("B40 the fog is the game's again", Mathf.Abs(after.End - after.GameEnd) < 0.01f && Apart(after.Colour, after.GameColour) < 0.005f
                && Mathf.Abs(after.End - before.End) < 15f, $"end {before.End:F0} before, {after.End:F0} after");
        }

        // The mean brightness of the pixels the funnel covers, with it drawn and without.
        private IEnumerator Against()
        {
            foreach (float distance in new[] { 100f, 200f })
            {
                Teleport(Character(), OnGround(_stage - _view * distance));
                yield return Eye(distance, 45f);
                Engine.Start(Standing(TornadoKind.Normal, 45), 45);
                yield return Wait(4f);
                var funnel = Engine.Vortexes.FirstOrDefault()?.View?.Model.Root.GetComponentsInChildren<Renderer>(true)
                    .FirstOrDefault(r => r.name == "Tornado");
                if (!funnel) { Check($"B41 {distance:F0} m: there is a funnel", false); Engine.End(); continue; }
                var pictures = new List<Color32[]>();
                yield return Screen32(pictures);
                funnel.forceRenderingOff = true;
                yield return Frames(2);
                yield return Screen32(pictures);
                double with = 0, without = 0;
                long n = 0;
                for (int i = 0; i < pictures[0].Length; i++)
                {
                    Color32 a = pictures[0][i], b = pictures[1][i];
                    if (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) <= 12) continue;
                    with += (a.r + a.g + a.b) / 3.0;
                    without += (b.r + b.g + b.b) / 3.0;
                    n++;
                }
                double difference = n == 0 ? 0 : Math.Abs(with - without) / n;
                Check($"B41 {distance:F0} m: the funnel stands out from the sky by 20 of 255", difference >= 20,
                    $"{difference:F1} over {n} pixels");
                Engine.End();
                NearView.End();
            }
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
            foreach (var trigger in triggers)
            {
                Teleport(character, trigger.bounds.center);
                yield return Wait(4f);
                if (inside = camera.InAmbientTrigger) break;
            }
            if (!inside) { Skip("B42 in a house", $"no interior found among {triggers.Count}"); yield break; }
            _stage = OnGround(character.GetPlayerPosition() + Vector3.forward * 40f);
            Engine.Start(Standing(TornadoKind.Normal, 45), 45);
            yield return Wait(4f);
            _seen.TryGetValue(0, out var s);
            Check("B42 in a house: no fog, tint or shake",
                Apart(s.Colour, s.GameColour) < 0.005f && Mathf.Abs(s.End - s.GameEnd) < 0.01f && WeightOn(camera) == 0f
                && NearView.Views.TryGetValue(0, out var view) && view.Closeness <= 0f,
                $"end {s.End:F0}, weight {WeightOn(camera):F2}");
            Engine.End();
            NearView.End();
        }
    }
}
