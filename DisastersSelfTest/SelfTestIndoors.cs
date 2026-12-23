// Mode = indoors (also a section of Mode = all): what counts as shelter in the game's own buildings and caves. Inside the
// Bank, the Village Mall, the Museum, the Ice Cave and Cave_Coin a player is sheltered and a passing tornado leaves them;
// just outside, under open sky and still in the special scene's loading zone, they are in the open. Test copies only.
using System;
using System.Collections;
using System.Linq;
using Disasters;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private sealed class ShelterPlace
        {
            internal string Name, Scene;
            internal Vector3 Area, Inside;
            internal Vector3? Door;
        }

        // Area is the SpecialSceneArea's own position, by its door; Inside is a point a little over the floor in there, taken
        // from the scene's lamps and things. Only the Ice Cave's door is known by itself.
        private static readonly ShelterPlace[] ShelterPlaces =
        {
            new ShelterPlace { Name = "Bank", Scene = "City_Bank", Area = new Vector3(-288.5f, 42.4f, -167.8f), Inside = new Vector3(-289f, 42.5f, -164f) },
            new ShelterPlace { Name = "VillageMall", Scene = "Mall", Area = new Vector3(275.5f, 46.7f, -208f), Inside = new Vector3(281f, 43f, -230f) },
            new ShelterPlace { Name = "Museum", Scene = "Museum", Area = new Vector3(-615.5f, 61.2f, -286.8f), Inside = new Vector3(-628f, 64f, -286f) },
            new ShelterPlace { Name = "IceCave", Scene = "IceCave", Area = new Vector3(-106.9f, 359.5f, 877.3f), Inside = new Vector3(-139.5f, 360.5f, 853.9f),
                        Door = new Vector3(-107f, 360.5f, 876f) },
            new ShelterPlace { Name = "Cave_Coin", Scene = "Cave_Coin", Area = new Vector3(-491.6f, 11.9f, 268f), Inside = new Vector3(-519f, 12f, 294f) },
        };

        private static int WorldSolids => LayerMask.GetMask("Building", "World", "WorldLarge", "Road", "Terrain");

        private IEnumerator IndoorsSection()
        {
            yield return Ready();
            HookLog(null);
            foreach (var place in ShelterPlaces)
            {
                yield return Guard("indoors " + place.Name, OnePlace(place), 150f);
                yield return PlayerDone();
            }
            UnhookLog();
            Check("D no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }

        private IEnumerator OnePlace(ShelterPlace place)
        {
            string name = place.Name, sceneName = "WobblyIsland_Special_" + place.Scene;
            yield return Teleport(place.Area);
            var loaded = new Outcome();
            yield return Until(() => SceneManager.GetSceneByName(sceneName).isLoaded, 30f, loaded);
            Check($"indoors {name}: its scene is loaded", loaded.Ok, sceneName);
            if (!Physics.Raycast(place.Inside, Vector3.down, out var floor, 15f, WorldSolids, QueryTriggerInteraction.Ignore))
            {
                Check($"indoors {name}: a floor inside", false, $"none under {place.Inside}");
                yield break;
            }

            yield return Stand(floor.point);
            var at = Hip();
            Check($"indoors {name}: the player is inside", Vector3.Distance(at, floor.point) < 6f, $"{at}, meant {floor.point}");
            var signal = ShelterHere();
            Check($"indoors {name}: inside counts as sheltered", signal != null, signal ?? "no signal");

            var plan = PlanAt(at, 45, 8, 8f, null, out var meets);
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            double nearest = double.MaxValue;
            bool told = false, pictured = false;
            ShowUi(false);
            Engine.Start(plan, _lead);
            yield return Watching(20f, () =>
            {
                seen.Look(id, 0, from);
                told |= Caught(id)?.State.Told == true;
                if (Engine.Vortexes.Count == 0) return;
                var here = Hip();
                double d = Catch.Distance(ObjectCatch.Twister(Engine.Vortexes[0]), new V3(here.x, here.y, here.z));
                nearest = Math.Min(nearest, d);
                if (!pictured && d < 20) { pictured = true; StartCoroutine(Shot($"indoors-{name}-in")); }
            });
            if (!pictured) yield return Shot($"indoors-{name}-in");
            Engine.StopAll();
            var over = Ground.Terrain(at.x, at.z, out var h) ? $"{h - at.y:F0} m" : "unknown";
            Info($"DATA indoors {name} inside: signal {signal ?? "none"}, tornado came to {nearest:F0} m, ground there is {over} above the player, " +
                 $"skip logged {told}, {seen}");
            Check($"indoors {name}: not lifted as a tornado passes", nearest < 15 && seen.Lifts == 0 && seen.Pushes == 0 && !seen.Knocked,
                  $"came to {nearest:F0} m, {seen}");
            Engine.End();

            Vector3 door;
            bool straight = true;
            if (place.Door is Vector3 known) door = known;
            else if (!OpenBeside(new Vector3(place.Area.x, floor.point.y, place.Area.z), out door, out straight))
            {
                Check($"indoors {name}: open ground just outside", false, "none within 80 m");
                yield break;
            }
            yield return Stand(door);
            var outside = Hip();
            var there = ShelterHere();
            bool zone = Physics.OverlapSphere(outside, 0.2f, ~0, QueryTriggerInteraction.Collide)
                .Any(c => c && c.GetComponentInParent<SpecialSceneArea>());
            int rays = Ground.RoofRays(outside + Vector3.up, Character().transform);
            Info($"DATA indoors {name} outside: at {outside}, {Vector3.Distance(outside, at):F0} m from inside, straight way out {straight}, " +
                 $"roof rays {rays}, in the loading zone {zone}, signal {there ?? "none"}");
            yield return Shot($"indoors-{name}-out");
            Check($"indoors {name}: just outside, under open sky, not sheltered", rays == 0 && there == null && Vector3.Distance(outside, door) < 6f,
                  $"roof rays {rays}, signal {there ?? "none"}, {Vector3.Distance(outside, door):F0} m from the spot meant");
        }

        // The mod's own reading, as PlayerCatch takes it.
        private static string ShelterHere(int local = 0)
        {
            var head = Hip(local) + Vector3.up;
            return PlayerRules.Signal(Ground.RoofRays(head, Character(local).transform), Ground.InAmbient(head), Ground.InTunnel(head));
        }

        // The nearest place to stand under open sky, taking first one with a straight way to it from the building's door area.
        private static bool OpenBeside(Vector3 from, out Vector3 found, out bool straight)
        {
            found = default;
            straight = false;
            bool any = false;
            for (float r = 4f; r <= 80f; r += 2f)
                for (float a = 0f; a < 360f; a += 11.25f)
                {
                    var p = from + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                    if (!Physics.Raycast(p + Vector3.up * 6f, Vector3.down, out var hit, 16f, WorldSolids, QueryTriggerInteraction.Ignore)
                        || Mathf.Abs(hit.point.y - from.y) > 6f) continue;
                    var at = hit.point;
                    if (Ground.RoofRays(at + Vector3.up * 1.5f, null) > 0 || Ground.InTunnel(at + Vector3.up * 1.5f)
                        || Physics.CheckSphere(at + Vector3.up * 1.6f, 0.8f, LayerMask.GetMask("Building", "World", "WorldLarge"),
                                               QueryTriggerInteraction.Ignore)) continue;
                    if (!Physics.Linecast(from + Vector3.up * 1.2f, at + Vector3.up * 1.2f, WorldSolids, QueryTriggerInteraction.Ignore))
                    {
                        found = at;
                        straight = true;
                        return true;
                    }
                    if (!any) { found = at; any = true; }
                }
            return any;
        }
    }
}
