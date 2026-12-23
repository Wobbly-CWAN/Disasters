// Mode = all: every section in one launch. Each cleans up after itself, so the next starts from the same place. A section has
// a tag: "seed" ones want a copy seeded with a real save (the runner's --seed <archive> and --slot), "free" ones don't.
// Skip takes names or tags. The minutes are estimates, about 70 for the seed sections and 49 for the free ones.
using System;
using System.Collections;
using System.Linq;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        protected override float WorldLimit => 8800f;

        private IEnumerator Everything()
        {
            yield return Wait(5f);
            var start = Character().GetPlayerPosition();
            // Players, cars and objects first, then saves, shelter and night; census last of the seeded ones. Cost at the very end, as it adds a second player.
            var runs = new (string Name, string Tag, float Minutes, Func<IEnumerator> Run, float Limit)[]
            {
                ("bigger", "seed", 15f, Bigger, 1400f),
                ("players", "seed", 8f, Players, 900f),
                ("driven", "seed", 4f, Driven, 500f),
                ("air", "seed", 14f, Air, 2100f),
                ("several", "seed", 4f, Several, 570f),
                ("catch", "seed", 16f, Catching, 1500f),
                ("saves", "seed", 15f, Saves, 1300f),
                ("indoors", "seed", 5f, IndoorsSection, 800f),
                ("night", "free", 5f, NightSection, 700f),
                ("rain", "free", 4f, RainSection, 450f),
                ("dust", "free", 7f, DustSection, 700f),
                ("rooms", "free", 9f, RoomsSection, 1100f),
                ("engine", "seed", 2f, EngineRun, 300f),
                ("census", "seed", 7f, Census, 1200f),
                ("tornado", "free", 2.5f, TornadoRun, 1200f),
                ("live", "free", 5f, () => Live(false), 900f),
                ("super", "free", 6f, () => Live(true), 900f),
                ("wind", "free", 6f, Wind, 1200f),
                ("look", "free", 4f, () => Look(false), 700f),
                ("storm", "free", 4f, StormSection, 500f),
                ("stormwind", "free", 2f, StormWind, 450f),
                ("events", "free", 4f, EventsSection, 500f),
                ("cost", "free", 3f, () => Look(true), 400f),
            };
            var skip = _skip.Value.Split(',').Select(x => x.Trim()).ToList();
            var chosen = runs.Where(r => !skip.Contains(r.Name) && !skip.Contains(r.Tag)).ToList();
            // The wind run has the engine reading in it.
            if (chosen.Any(r => r.Name == "wind")) chosen.RemoveAll(r => r.Name == "engine");
            // The storm section has B44 in a storm in it.
            if (chosen.Any(r => r.Name == "storm")) chosen.RemoveAll(r => r.Name == "stormwind");
            Info($"DATA all: {string.Join(", ", chosen.Select(r => r.Name))}; about {chosen.Sum(r => r.Minutes):F0} minutes");
            foreach (var run in chosen)
            {
                Info($"DATA all: {run.Name} [{run.Tag}, about {run.Minutes} min] at {Time.realtimeSinceStartup:F0} s");
                yield return Guard(run.Name, run.Run(), run.Limit);
                yield return Guard(run.Name + " cleanup", CleanUp(start), 400f);
            }
        }

        private IEnumerator CleanUp(Vector3 start)
        {
            Restore();
            _tornado = null;
            UnhookLog();
            _mooAges.Clear();
            _mooStates.Clear();
            // The live and wind sections end by leaving the world.
            if (_left)
            {
                _left = false;
                var menu = new Outcome();
                yield return Until(() => OnMainMenu, 120f, menu);
                if (!menu.Ok) { Check("the main menu loads", false, "120 s"); yield break; }
                yield return Wait(3f);
                var back = new Outcome();
                yield return EnterWorld(SaveSlot.Value, back);
                if (!back.Ok) yield break;
                _spawned.Clear();
                yield return Wait(10f);
            }
            ShowUi(true);
            foreach (var player in Net.LocalPlayers.ToList()) ModMenu.Close(player);
            yield return DropJoinedPlayers();
            var employment = LocalPc(0).GetPlayerControllerEmployment();
            if (employment.GetActiveJob()) employment.RequestQuitJob(false);
            yield return Wait(3f);
            var character = Character();
            character.SetPlayerPositionAndRotation(start + Vector3.up * 1.5f, character.GetPlayerRotation(), true);
            yield return Wait(10f);
        }
    }
}
