// Mode = rooms (also a section of Mode = all): the storm kept out of buildings. B256 the roofs are found, B257 nothing of the
// storm is in a room and the funnel ends over it, B258 what the rays cost, B259 the frame time with it on and off. Pictures in
// pairs, with the rooms setting off and on at the same moment: in the Mall and the Bank, out of a window, into a village house
// from the street and in its doorway, a tornado crossing a house, split screen, the Ice Cave, and the lift alone, by hand and
// by itself. Look at the pictures: nothing here judges them.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;
using Sky = Disasters.Storm;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static readonly Vector3 VillageStreet = new Vector3(300f, 39f, -141f);
        // A lamp in each, from the graphics work's list.
        private static readonly (string Name, Vector3 Lamp)[] RoofPlaces =
        {
            ("petrol station", new Vector3(-513.15f, 93.97f, 211.58f)),
            ("hospital", new Vector3(-220.22f, 43.91f, 15.44f)),
        };

        private IEnumerator RoomsSection()
        {
            yield return Ready();
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ReadWeathers();
            Check("B256 the weathers can be read", w != null);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            double lift = Tuning.Lift, strength = Tuning.Strength, wind = Tuning.Wind, rooms = Tuning.Rooms;
            bool skyOff = Sky.Off;
            // Nothing takes the player away from where the pictures are.
            Tuning.Lift = 0.01;
            Tuning.Strength = 0;
            Tuning.Wind = 0;
            Tuning.Rooms = 1;
            HookLog(null);
            try
            {
                yield return SetTimeAndWait(DayTime);
                w.Set(w.Calm);
                ShowUi(false);
                Sky.Off = true;
                yield return Guard("rooms Mall", InRoom("R1-mall", ShelterPlaces[1]), 100f);
                yield return Guard("rooms Bank", InRoom("R2-bank", ShelterPlaces[0]), 100f);
                yield return Guard("rooms window", RoomsWindow(), 80f);
                yield return Guard("rooms house", House(""), 180f);
                foreach (var (name, lamp) in RoofPlaces) yield return Guard("rooms " + name, Roof(name, lamp), 60f);
                yield return Guard("rooms split", RoomsSplit(), 100f);
                yield return Guard("rooms cave", RoomsCave(), 80f);
                // Once more in the storm, with its dark sky and tint.
                Sky.Off = false;
                w.Set(w.Storm);
                yield return Wait(8f);
                yield return Guard("rooms storm Bank", InRoom("R9-storm-bank", ShelterPlaces[0]), 100f);
                yield return Guard("rooms storm house", House("storm-"), 180f);
                Check("B256 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                Tuning.Lift = lift;
                Tuning.Strength = strength;
                Tuning.Wind = wind;
                Tuning.Rooms = rooms;
                Rooms.NoShrink = Rooms.NoLift = false;
                Rooms.Forced = null;
                Sky.Off = skyOff;
                UnhookLog();
                Unpin();
                ShowUi(true);
                RestoreClock();
                RestoreSky();
                RestoreFrameRate();
                Engine.End();
                Teleport(Character(), home);
            }
        }

        private static bool FloorUnder(Vector3 at, out Vector3 floor)
        {
            bool hit = Physics.Raycast(at, Vector3.down, out var info, 15f, WorldSolids, QueryTriggerInteraction.Ignore);
            floor = hit ? info.point : at;
            return hit;
        }

        // The way with the longest clear view from a camera.
        private static Vector3 Longest(Vector3 eye)
        {
            var best = Vector3.forward;
            float far = -1f;
            for (int a = 0; a < 360; a += 15)
            {
                var way = Quaternion.Euler(0, a, 0) * Vector3.forward;
                float d = Physics.Raycast(eye, way, out var hit, 60f, WorldSolids, QueryTriggerInteraction.Ignore) ? hit.distance : 60f;
                if (d > far) { far = d; best = way; }
            }
            return best;
        }

        private IEnumerator Put(Vector3 at)
        {
            Engine.End();
            Unpin();
            ShowUi(false);
            yield return Teleport(at);
        }

        // A 78 m tornado that stays on a spot, in its full life, with the camera fixed.
        private IEnumerator Held(Vector3 stage, Vector3 eye, Vector3 look)
        {
            Engine.End();
            yield return Frames(2);
            _stage = stage;
            var plan = Standing(TornadoKind.Normal, 78);
            Engine.Start(plan, plan.PlannedArrival + 5);
            yield return Pin(eye, look);
            yield return Wait(4f);
        }

        private IEnumerator Pair(string name, bool checks = true)
        {
            Tuning.Rooms = 0;
            yield return Wait(1.5f);
            yield return Shot($"rooms-{name}-off");
            Tuning.Rooms = 1;
            yield return Wait(4f);
            yield return Shot($"rooms-{name}-on");
            Info($"DATA B257 {name}: share {string.Join(";", ModCameras.All.Select(c => $"{Rooms.Share(c.Camera.transform.position):F2}"))}, " +
                 $"tiles {Rooms.Tiles}, lifted {Raises()}");
            if (checks) Outside(name);
        }

        private static string Raises() => string.Join(" ", Engine.Vortexes.Where(v => v.View?.Model != null)
            .SelectMany(v => v.View.Model.RaisedParts(v.Vortex.Life))
            .Select(p => $"[{p.Name} {p.Raised:F1} m, ends at {p.Bottom:F1}]"));

        // No puff's middle in a room, and no lifted part's lowest point under what it was lifted over.
        private void Outside(string name)
        {
            int puffs = 0, inside = 0;
            foreach (var system in Object.FindObjectsOfType<ParticleSystem>())
            {
                if (!system.name.StartsWith("Disasters ")) continue;
                var particles = new ParticleSystem.Particle[system.particleCount];
                int count = system.GetParticles(particles);
                for (int i = 0; i < count; i++)
                {
                    puffs++;
                    if (Rooms.Within(particles[i].position)) inside++;
                }
            }
            Check($"B257 {name}: no puff's middle is in a room", inside == 0, $"{inside} of {puffs}");
            var low = Engine.Vortexes.Where(v => v.View?.Model != null)
                .SelectMany(v => v.View.Model.RaisedParts(v.Vortex.Life)).Where(p => p.Bottom < p.Raised - 0.1).ToList();
            Check($"B257 {name}: every lifted part ends over its rooms", low.Count == 0, Raises());
        }

        private IEnumerator InRoom(string name, ShelterPlace place)
        {
            yield return Put(place.Area);
            if (!FloorUnder(place.Inside, out var floor)) { Check($"B256 {name}: a floor inside", false); yield break; }
            yield return Stand(floor);
            var eye = floor + Vector3.up * 1.7f;
            var way = Longest(eye);
            var stage = OnGround(eye + way * 8f);
            yield return Held(stage, eye, eye + way * 10f);
            Check($"B256 {name}: the room is found", Rooms.Share(eye) >= 0.99, $"share {Rooms.Share(eye):F2}, {Rooms.Tiles} tiles");
            yield return Pair(name);
            // The lift alone: is its margin enough for the funnel's wobble.
            Rooms.NoShrink = true;
            yield return Wait(1f);
            yield return Shot($"rooms-{name}-lift-only");
            Rooms.NoShrink = false;
        }

        // Toward the Bank's door and windows, with the tornado 60 m out there.
        private IEnumerator RoomsWindow()
        {
            var place = ShelterPlaces[0];
            yield return Put(place.Area);
            if (!FloorUnder(place.Inside, out var floor)) yield break;
            yield return Stand(floor);
            var eye = floor + Vector3.up * 1.7f;
            var way = place.Area - place.Inside;
            way.y = 0f;
            way.Normalize();
            yield return Held(OnGround(eye + way * 60f), eye, eye + way * 10f + Vector3.up);
            yield return Pair("R3-window");
            var funnel = Engine.Vortexes.FirstOrDefault()?.View?.Model?.RaisedParts(Engine.Vortexes[0].Vortex.Life).Any(p => p.Name == "Tornado") ?? false;
            Check("B257 R3-window: the funnel seen from inside is all there", !funnel, Raises());
        }

        // The point nearest the village street that is inside a building.
        private static bool FindHouse(out Vector3 floor)
        {
            for (float r = 2f; r <= 40f; r += 1.5f)
                for (float a = 0f; a < 360f; a += 10f)
                {
                    var p = VillageStreet + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                    if (!FloorUnder(p + Vector3.up * 2.5f, out floor)) continue;
                    var head = floor + Vector3.up * 1.7f;
                    if (Ground.RoofRays(head, null) == 5 && Ground.OpenSides(head, null) == 0) return true;
                }
            floor = default;
            return false;
        }

        private IEnumerator House(string prefix)
        {
            yield return Put(VillageStreet);
            if (!FindHouse(out var floor)) { Check("B256 a village house", false, $"none within 40 m of {VillageStreet}"); yield break; }
            if (!OpenBeside(floor, new List<Vector3>(), out var street, out bool straight)) { Check("B256 a street by the house", false); yield break; }
            var out_ = street - floor;
            out_.y = 0f;
            out_.Normalize();
            // The last covered spot on the way out.
            var door = floor;
            for (float d = 0.5f; d < 15f; d += 0.5f)
            {
                var p = floor + out_ * d + Vector3.up * 1.7f;
                if (Ground.RoofRays(p, null) < 3) break;
                door = p - Vector3.up * 1.7f;
            }
            Info($"DATA B256 {prefix}house at {floor}, door {door}, street {street}, straight way {straight}");
            var head = floor + Vector3.up * 1.7f;
            var from = door + out_ * 8f + Vector3.up * 1.7f;
            yield return Stand(floor);
            var stage = OnGround(floor);
            yield return Held(stage, from, head);
            yield return Pair(prefix + "R4-street-in");
            var threshold = door + Vector3.up * 1.7f;
            yield return Pin(threshold, head);
            yield return Wait(2f);
            yield return Pair(prefix + "R5-door-in");
            yield return Pin(threshold, threshold + out_ * 10f);
            yield return Wait(2f);
            yield return Pair(prefix + "R5-door-out");
            yield return Pin(door + out_ * 40f + Vector3.up * 4f, stage + Vector3.up * 20f);
            yield return Wait(2f);
            yield return Pair(prefix + "R6-lifted-40m");
            Check($"B256 {prefix}R4: the house is found", Rooms.Share(head) >= 0.5, $"share {Rooms.Share(head):F2}");
            yield return Crossing(prefix, floor, out_, from, head);
            if (prefix.Length > 0) yield break;
            yield return ByHand(stage, out_, door);
            yield return Cost(stage, from, head);
        }

        // One that comes over the house, watched all the way.
        private IEnumerator Crossing(string prefix, Vector3 floor, Vector3 out_, Vector3 from, Vector3 head)
        {
            Engine.End();
            yield return Frames(2);
            var plan = PlanOn(floor, 78, 10, 5);
            if (plan == null) { Check($"B257 {prefix}crossing: a path over the house", false); yield break; }
            yield return Pin(from, head);
            Engine.Start(plan, _lead);
            for (int i = 0; i < 6; i++)
            {
                yield return Wait(i == 0 ? 6f : 1.5f);
                yield return Shot($"rooms-{prefix}crossing-{i}");
                Info($"DATA B257 {prefix}crossing {i}: lifted {Raises()}");
                Outside($"{prefix}crossing {i}");
            }
            Engine.End();
        }

        // How a lifted funnel looks: every part 6 and 15 m up, from 40 and 150 m.
        private IEnumerator ByHand(Vector3 stage, Vector3 out_, Vector3 door)
        {
            Rooms.NoShrink = true;
            foreach (float distance in new[] { 40f, 150f })
            {
                yield return Held(stage, door + out_ * distance + Vector3.up * 4f, stage + Vector3.up * 25f);
                foreach (double metres in new[] { 0.0, 6, 15 })
                {
                    Rooms.Forced = metres;
                    yield return Wait(4f);
                    yield return Shot($"rooms-hand-{metres:F0}m-from{distance:F0}");
                }
                Rooms.Forced = null;
            }
            Rooms.NoShrink = false;
        }

        private IEnumerator Cost(Vector3 stage, Vector3 eye, Vector3 look)
        {
            Engine.End();
            yield return Frames(3);
            _stage = stage;
            var plan = Standing(TornadoKind.Normal, 78);
            yield return Pin(eye, look);
            Engine.Start(plan, plan.PlannedArrival + 5);
            var all = new List<double>();
            var idle = new List<double>();
            var reading = new List<double>();
            int read = 0;
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                double ms = Rooms.Milliseconds;
                all.Add(ms);
                (Rooms.TilesRead > read ? reading : idle).Add(ms);
                read = Rooms.TilesRead;
            }
            long rays = Rooms.Rays;
            int tiles = Rooms.TilesRead;
            yield return Wait(30f);
            double a = At95(all), b = At95(idle), c = At95(reading);
            Info($"DATA B258 95th: all {a:F2} ms, frames that read a tile {c:F2} ms ({reading.Count}), others {b:F2} ms ({idle.Count}); " +
                 $"{Rooms.Tiles} tiles held, {tiles} read at first; then {(Rooms.Rays - rays) / 30.0:F0} rays and {(Rooms.TilesRead - tiles) / 30.0:F1} tiles a second");
            Check("B258 the rooms cost under 0.7 ms (95th)", a < 0.7, $"{a:F2} ms");
            Check("B258 and under 0.3 ms once the tiles are read (95th)", b < 0.3, $"{b:F2} ms");
            _vsync = QualitySettings.vSyncCount;
            _cap = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            List<float> on = new List<float>(), off = new List<float>();
            for (int pass = 0; pass < 2; pass++)
            {
                Tuning.Rooms = 1;
                yield return Median(on, new List<float>());
                Tuning.Rooms = 0;
                yield return Median(off, new List<float>());
            }
            Tuning.Rooms = 1;
            RestoreFrameRate();
            Info($"DATA B259 frameOn={string.Join(";", on.Select(v => v.ToString("F2")))} frameOff={string.Join(";", off.Select(v => v.ToString("F2")))} ms");
            Check("B259 frame time within 5% with it on", on.Average() <= 1.05f * off.Average(), $"{on.Average():F2} and {off.Average():F2} ms");
        }

        private static double At95(List<double> values)
        {
            if (values.Count == 0) return 0;
            var sorted = values.OrderBy(v => v).ToList();
            return sorted[sorted.Count * 95 / 100];
        }

        private IEnumerator Roof(string name, Vector3 lamp)
        {
            yield return Put(lamp);
            if (!FloorUnder(lamp, out var floor)) { Check($"B256 {name}: a floor under its lamp", false); yield break; }
            yield return Stand(floor);
            var eye = floor + Vector3.up * 1.7f;
            yield return Held(OnGround(eye + Vector3.forward * 60f), eye, eye + Longest(eye) * 10f);
            Check($"B256 {name}: the roof is found", Rooms.Share(eye) >= 0.5, $"share {Rooms.Share(eye):F2} at {eye}");
        }

        private IEnumerator RoomsSplit()
        {
            var place = ShelterPlaces[0];
            yield return Put(place.Area);
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            Check("B257 a second local player", join.Ok, join.Detail);
            if (!join.Ok || !FloorUnder(place.Inside, out var floor) || !OpenBeside(place.Area, new List<Vector3>(), out var street, out _))
            {
                yield return DropJoinedPlayers();
                yield break;
            }
            yield return Stand(floor);
            Teleport(Character(1), street);
            var eye = floor + Vector3.up * 1.7f;
            var way = Longest(eye);
            _stage = OnGround(eye + way * 8f);
            var plan = Standing(TornadoKind.Normal, 78);
            Engine.Start(plan, plan.PlannedArrival + 5);
            var pcs = LocalPcs();
            var eyes = new[] { eye, street + Vector3.up * 1.7f };
            var looks = new[] { eye + way * 10f, _stage + Vector3.up * 10f };
            for (int i = 0; i < pcs.Count && i < 2; i++)
            {
                if (!_focus[i])
                {
                    _focus[i] = new GameObject("DisastersSelfTest camera focus " + i);
                    _focus[i].AddComponent<CameraFocusLookAt>();
                }
                _focus[i].transform.SetPositionAndRotation(eyes[i], Quaternion.LookRotation(looks[i] - eyes[i], Vector3.up));
                pcs[i].SetOwnerCameraFocus(_focus[i].GetComponent<CameraFocusLookAt>());
                pcs[i].SetAllUIVisible(false);
            }
            yield return Wait(5f);
            yield return Pair("R7-split");
            Engine.End();
            Unpin();
            yield return DropJoinedPlayers();
        }

        private IEnumerator RoomsCave()
        {
            var place = ShelterPlaces[3];
            yield return Put(place.Area);
            if (!FloorUnder(place.Inside, out var floor)) yield break;
            yield return Stand(floor);
            var eye = floor + Vector3.up * 1.7f;
            var way = Longest(eye);
            yield return Held(OnGround(eye + way * 20f), eye, eye + way * 10f);
            yield return Pair("R8-icecave", false);
        }
    }
}
