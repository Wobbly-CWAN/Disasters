// Mode = all: every run in one launch, on a copy seeded with a real save (the runner's --seed <archive> and --slot). Each
// run cleans up after itself, so the next starts from the same place. It takes long: give the runner TIMEOUT=9000.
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
        protected override float WorldLimit => 9000f;

        private IEnumerator Everything()
        {
            yield return Wait(5f);
            var start = Character().GetPlayerPosition();
            // Saves first, while the world is closest to the seeded one; catch last, as it reloads the world.
            var runs = new (string Name, Func<IEnumerator> Run, float Limit)[]
            {
                ("saves", Saves, 1500f),
                ("tornado", TornadoRun, 1200f),
                ("live", () => Live(false), 900f),
                ("super", () => Live(true), 900f),
                ("wind", Wind, 900f),
                ("census", Census, 1200f),
                ("catch", Catching, 2400f),
            };
            foreach (var run in runs)
            {
                Info($"DATA all: {run.Name}");
                yield return Guard(run.Name, run.Run(), run.Limit);
                yield return Guard(run.Name + " cleanup", CleanUp(start), 120f);
            }
        }

        private IEnumerator CleanUp(Vector3 start)
        {
            Restore();
            _tornado = null;
            UnhookLog();
            _mooAges.Clear();
            _mooStates.Clear();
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
