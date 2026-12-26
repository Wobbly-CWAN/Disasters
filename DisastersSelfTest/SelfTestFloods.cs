// Floods summoned one after another (Mode = round, part "floods", about 9 minutes): section 8 of plan-flood-again, which has
// the rows of parts "summon" and "hang" in it. In order: H1 with the mod's keeper off and the sea raised by hand; S0 to S5;
// then one high water through Farm, Beach, City, "Stop all", City and "Stop all" again, with H1 to H5 on its way down and A0
// to A4 for the hand-overs. The rules are B850 to B865 in DisastersTests. It leaves no flood, tornado or changed setting.
// Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Wet = Disasters.Water;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private Action _floodsBack;

        // Heard in every physics step from row 2 on: the largest step of the sea's level, the speed on both sides of each
        // flood's first step, and the lowest the sea has been since.
        private bool _floodsHear;
        private double _floodsStep, _floodsStepAt, _floodsLow;
        // The sea's speed at every physics step, the steps each flood began at, and what the guard said.
        private readonly List<double> _floodsSpeeds = new List<double>();
        private readonly List<int> _floodsStarts = new List<int>();
        private readonly List<string> _floodsSaid = new List<string>();

        private void RestoreFloods()
        {
            var back = _floodsBack;
            _floodsBack = null;
            back?.Invoke();
        }

        private IEnumerator FloodsListen()
        {
            double last = ModSea.Level;
            int begun = FloodEvent.Begun;
            while (_floodsHear)
            {
                yield return new WaitForFixedUpdate();
                double level = ModSea.Level, now = (level - last) / Time.fixedDeltaTime;
                if (Math.Abs(level - last) > _floodsStep)
                {
                    _floodsStep = Math.Abs(level - last);
                    _floodsStepAt = level;
                }
                if (FloodEvent.Begun != begun)
                {
                    begun = FloodEvent.Begun;
                    _floodsStarts.Add(_floodsSpeeds.Count);
                    _floodsLow = level;
                }
                _floodsLow = Math.Min(_floodsLow, level);
                last = level;
                _floodsSpeeds.Add(now);
            }
        }

        // Faster until something is so, then the sea's own pace again.
        private IEnumerator FloodsHurry(string what, double fast, Func<FloodRun, bool> done, float limit)
        {
            var run = FloodEvent.Run;
            if (run == null) yield break;
            run.TestWarn = 20;
            run.TestFast = fast;
            yield return F5Wait(what, () => FloodEvent.Run != run || done(run), limit, () => FloodEvent.Debug());
            run.TestWarn = run.TestFast = null;
        }

        // The page with a size picked, ready for Start.
        private IEnumerator FloodsPage(string name)
        {
            SummonForget();
            yield return SummonOpen(FloodTexts.Button, new Outcome());
            yield return SummonPick(1, name, true);
        }

        private IEnumerator FloodsStart()
        {
            KitProbe.Press(Presser, "Start");
            yield return null;
        }

        // A summon, and 5 s of the new flood at its own pace. One that doesn't take over costs its row only: everything is
        // stopped and the flood is summoned from the flat sea.
        private IEnumerator FloodsSummon(string row, IEnumerator press, FloodWish instead, Outcome got)
        {
            int begun = FloodEvent.Begun;
            double level = ModSea.Level;
            F4Told.Clear();
            yield return press;
            var done = new Outcome();
            yield return Until(() => FloodEvent.Begun > begun && FloodEvent.Run != null, 10f, done);
            got.Ok = done.Ok;
            Info($"DATA floods {row}: summoned at {level:F1}, {FloodEvent.Debug()}, {Wet.Guard.Count} things remembered; told {string.Join(" | ", F4Told)}");
            if (ModMenu.IsOpen(Presser)) ModMenu.Close(Presser);
            if (!done.Ok)
            {
                Check($"floods {row} takes over", false, FloodEvent.LastRefusal ?? "nothing began");
                yield return SummonStopAll($"floods {row} again");
                FloodEvent.Summon(Presser, instead);
                yield return Until(() => FloodEvent.Run != null, 5f, new Outcome());
                if (FloodEvent.Run != null) FloodEvent.Run.TestWarn = 20;
            }
            yield return Wait(5f);
        }

        private static FloodWish FloodsWish(FloodSize size, double waves = 2) =>
            new FloodWish { Size = size, Length = 1, High = FloodPlan.High, Waves = waves };

        private IEnumerator FloodsSection()
        {
            yield return F5Setup();
            var size = Settings.FloodSize.Value;
            var made = new List<Tracked>();
            var lines = new List<string>();
            EventHandler<LogEventArgs> hear = (_, e) =>
            {
                var text = e.Data?.ToString() ?? "";
                if (text.StartsWith("hanging:", StringComparison.Ordinal)) Info("DATA floods keeper " + text);
                if (text.StartsWith("high water: '", StringComparison.Ordinal)) _floodsSaid.Add(text);
                if (e.Level <= LogLevel.Error || text.Contains("is lost") || text.StartsWith("high water: begun", StringComparison.Ordinal)) lines.Add(text);
            };
            var ears = ModPatches.Group(this, "floods ears", g => g.Patch(
                typeof(ModNotify).GetMethods().First(m => m.Name == "Show"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(F4Ears))));
            Plugin.Write.LogEvent += hear;
            _floodsBack = () =>
            {
                _floodsHear = false;
                Plugin.Write.LogEvent -= hear;
                Wet.Hanging.TestOff = false;
                Disasters.Storm.Off = false;
                Settings.FloodSize.Value = size;
                SummonForget();
                Unpin();
                ShowUi(true);
                if (ModMenu.IsOpen(Presser)) ModMenu.Close(Presser);
                _aimKind = TornadoKind.Normal;
                FloodEvent.Stop(FloodStop.Asked);
                Engine.End();
                if (Wet.HighWater.On) Wet.HighWater.End(true);
                HangDespawn();
                foreach (var one in made)
                    if (one.Original) Despawn(one.Original);
                ears.Harmony.UnpatchSelf();
            };
            try
            {
                yield return Ready();
                // The world's own pace: F5Setup halves it.
                Settings.FloodLength.Value = 1f;
                Disasters.Weather.Tuning.WaveNow = 0;
                yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On && Engine.Vortexes.Count == 0, 90f, new Outcome());

                // Row H1 first, without the keeper.
                F5Stand(HangRoof + Vector3.up * 0.5f);
                yield return Wait(4f);
                yield return HangOff();

                SummonForget();
                yield return SummonBasics();
                yield return FloodsChain(made, lines);
                Check("floods no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                RestoreFloods();
                RestoreFlood5();
            }
        }

        private IEnumerator FloodsChain(List<Tracked> made, List<string> lines)
        {
            // ---------------------------------------------------------------- row 2: things in the street, Farm
            yield return Teleport(F23Street);
            if (!F4Roof()) { Check("floods a roof over y 50 near the street", false, "none within 80 m"); yield break; }
            var street = new Vector3(F23Street.x, Character().GetCenterFeetPosition().y, F23Street.z);
            var way = new Vector3(10f, 0f, 4f).normalized;
            var side = new Vector3(-4f, 0f, 10f).normalized;
            string car = VehicleAddress(PlainCar);
            Tracked own = null, parked = null, barrel = null;
            if (car == null) Skip("floods own and parked car", "no car loaded to copy");
            else
            {
                yield return F23Make("floods", car, street + way * 8f + Vector3.up * 0.3f, "own car", t => own = t);
                if (own != null) LocalPc(0).GetPlayerControllerEmployment().SetPersonalVehicle(own.Original.GetComponent<PlayerVehicle>());
                yield return F23Make("floods", car, street - way * 10f + Vector3.up * 0.3f, "parked car", t => parked = t);
            }
            yield return F23Make("floods", Barrel, street - way * 4f + side * 2f + Vector3.up * 0.3f, "loose barrel", t => barrel = t);
            made.AddRange(new[] { own, parked, barrel }.Where(t => t != null));
            var names = new[] { parked, barrel }.Where(t => t != null && t.Original).Select(t => t.Original.name).ToList();
            F5Stand(_f4Roof + Vector3.up * 0.5f);
            yield return Wait(3f);
            var parkedHome = parked != null ? parked.Original.transform.position : Vector3.zero;
            var barrelHome = barrel != null ? barrel.Original.transform.position : Vector3.zero;
            double waited = RandomEvents.Timer?.Waited ?? 0;

            _floodsStep = 0;
            _floodsStarts.Clear();
            _floodsSpeeds.Clear();
            _floodsSaid.Clear();
            lines.Clear();
            _floodsHear = true;
            StartCoroutine(FloodsListen());

            var got = new Outcome();
            yield return FloodsPage("Farm (big)");
            yield return FloodsSummon("Farm", FloodsStart(), FloodsWish(FloodSize.Big), got);
            if (FloodEvent.Run == null) yield break;
            yield return FloodsHurry("Farm rises", 20, r => r.Phase >= FloodPhase.Climb, 30f);
            yield return SummonOpen(null, new Outcome());
            var flood = PageRows().FirstOrDefault(r => r.Label == FloodTexts.Button);
            Check("floods A0 in the rise the Flood row is greyed with its reason",
                  flood != null && !flood.Enabled && flood.Help == FloodTexts.Already, $"{flood?.ToString()}, {flood?.Help}");
            KitProbe.Focus(Presser, FloodTexts.Button);
            yield return Wait(0.4f);
            yield return Shot("floods-greyed");
            ModMenu.Close(Presser);
            yield return FloodsHurry("Farm's top", 20, r => r.Phase >= FloodPhase.High, 60f);
            yield return Wait(2f);
            double top = ModSea.Level;
            Check("floods S6 Farm (big) reaches its level", top >= 59.8 && top <= 70.01, $"{top:F2} m, peak {FloodEvent.Run?.Plan.Peak:F2}");
            yield return Teleport(new Vector3(-1100f, (float)top + 1f, 150f));
            yield return F4Shot("floods-top-farm", new Vector3(-980f, 100f, 60f), new Vector3(-1100f, 66f, 150f));

            // ---------------------------------------------------------------- row 3: Beach while Farm falls
            yield return FloodsHurry("Farm falls to 60", 20, r => r.Phase >= FloodPhase.Fall && ModSea.Level <= 60.4, 60f);
            yield return Wait(5f);
            yield return FloodsPage("Beach (small)");
            var start = PageRows().FirstOrDefault(r => r.Label == "Start");
            Check("floods A1 in the fall Start is on and says it goes on from here",
                  start != null && start.Enabled && start.Help == FloodTexts.GoesOnHelp, $"{start?.ToString()}, {start?.Help}");
            yield return FloodsSummon("Beach", FloodsStart(), FloodsWish(FloodSize.Beach), got);
            var run = FloodEvent.Run;
            if (run == null) yield break;
            if (got.Ok)
                Check("floods A1 a lower peak: on down, no sirens, told so", run.Plan.Lowers && !FloodEvent.Siren && F4Told.Contains(FloodTexts.Lower),
                      $"lowers {run.Plan.Lowers}, siren {FloodEvent.Siren}, {string.Join(" | ", F4Told)}");
            yield return FloodsHurry("Beach's level", 10, r => r.Phase >= FloodPhase.High, 60f);
            yield return Wait(2f);
            Check("floods A1 S6 Beach stops at its peak", Math.Abs(ModSea.Level - run.Plan.Peak) <= 0.4 && run.Plan.Peak >= 15 && run.Plan.Peak <= 20.3,
                  $"{ModSea.Level:F2} m, peak {run.Plan.Peak:F2}");
            var resort = new Vector3(649.6f, 13f, -1259.9f);
            yield return Teleport(new Vector3(resort.x, (float)ModSea.Level + 1f, resort.z));
            Check("floods S6 the beach is under and the city's street is dry", ModSea.Depth(resort.x, resort.z) > 1 && ModSea.Depth(-283.6, -212.5) <= 0,
                  $"resort {ModSea.Depth(resort.x, resort.z):F1} m deep, city {ModSea.Depth(-283.6, -212.5):F1}");
            yield return F4Shot("floods-top-beach", new Vector3(600f, 45f, -1180f), resort);

            // ---------------------------------------------------------------- row 4: City without waves while Beach falls
            yield return FloodsHurry("Beach falls to 16", 20, r => r.Phase >= FloodPhase.Fall && ModSea.Level <= 16.5, 60f);
            yield return Wait(5f);
            double from = ModSea.Level;
            Disasters.Storm.Off = true;
            yield return FloodsSummon("City calm", FloodsCalm(), FloodsWish(FloodSize.Medium, 0), got);
            if (FloodEvent.Run == null) yield break;
            yield return FloodsHurry("City turns", 1, r => r.Phase >= FloodPhase.Climb && ModSea.Level > from + 0.5, 40f);
            Disasters.Storm.Off = false;
            if (got.Ok)
                Check("floods A2 a higher peak: the fall turns within 1.5 m and the sea rises", _floodsLow >= from - 1.5 && ModSea.Level > from,
                      $"from {from:F2}, lowest {_floodsLow:F2}, now {ModSea.Level:F2}");

            // ---------------------------------------------------------------- row 5: to the roof, the boats
            F5Stand(HangRoof + Vector3.up * 0.5f);
            yield return Wait(4f);
            yield return FloodsHurry("City's top", 20, r => r.Phase >= FloodPhase.High, 60f);
            yield return FloodsHurry("City falls to 45", 20, r => r.Phase >= FloodPhase.Fall && ModSea.Level <= 45.2, 60f);
            yield return HangBoats(true);

            // ---------------------------------------------------------------- row 6: H1 and H2 in the flood's own fall
            yield return HangFall("H1", false, () =>
            {
                var falling = FloodEvent.Run;
                if (falling == null || falling.Phase < FloodPhase.Fall) return;
                double rate = Math.Abs(falling.Plan.RateAt(falling.Age));
                falling.TestFast = rate > 0.01 ? HangSpeed / rate : 1;
            });
            if (FloodEvent.Run != null) FloodEvent.Run.TestFast = null;
            int kept = Wet.Hanging.FallingCount, afloat = Wet.Hanging.AfloatCount;
            if (kept == 0) Skip("floods a freed boat on the water takes no room", "nothing was let go");
            else Check("floods a freed boat on the water takes no room", afloat > 0, $"{kept} kept, {afloat} of them afloat");

            // ---------------------------------------------------------------- row 7: Stop all, and City again out of it
            yield return SummonOpen(null, new Outcome());
            KitProbe.Press(Presser, "Stop all");
            ModMenu.Close(Presser);
            yield return HangWatch("row 7 stop", 10);
            Check("floods row 7 no boat hangs over 5 s as Stop all takes the sea down", HangAll().All(b => b.Longest <= 5), HangTold(HangAll()));
            yield return FloodsPage("City (medium)");
            yield return FloodsSummon("City out of the stop", FloodsStart(), FloodsWish(FloodSize.Medium), got);
            if (FloodEvent.Run == null) yield break;
            if (got.Ok)
                Check("floods A3 out of Stop all it goes on, not stopped", FloodEvent.Run.Stopped == FloodStop.None, FloodEvent.Debug());
            yield return FloodsHurry("City's top again", 20, r => r.Phase >= FloodPhase.High, 70f);
            yield return Wait(2f);

            // ---------------------------------------------------------------- row 8: Stop all from the top, to the end
            yield return HangStop();
            var over = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 90f, over);
            _floodsHear = false;
            int lost = Wet.Guard.Lost;
            Check("floods row 8 the flood is over and the sea put back", over.Ok, $"level {ModSea.Level:F2}, {FloodEvent.Debug()}");
            Check("floods A1 to A3 no step of the sea over 0.3 m in any physics step", _floodsStep <= 0.3,
                  $"{_floodsStep:F3} m at most, at level {_floodsStepAt:F1}");
            // Five steps each side: one physics step may get two moves of the sea and the next none. 0.19 is 0.05 and 0.1 s of
            // the plan's hardest braking.
            var turns = _floodsStarts.Select(i => (Before: _floodsSpeeds.Skip(i - 5).Take(i < 5 ? 0 : 5).DefaultIfEmpty(double.NaN).Average(),
                                                   After: _floodsSpeeds.Skip(i).Take(5).DefaultIfEmpty(double.NaN).Average())).ToList();
            Check("floods A1 to A3 the sea's mean speed over 5 steps changes by under 0.19 m/s as every flood begins",
                  turns.Count == 4 && turns.All(s => Math.Abs(s.After - s.Before) < 0.19),
                  string.Join(", ", turns.Select(s => $"{s.Before:F3} to {s.After:F3}")));
            int begun = lines.Count(l => l.StartsWith("high water: begun", StringComparison.Ordinal));
            Check("floods A1 to A3 one high water through all four floods", begun == 1, $"begun {begun} times");

            // ---------------------------------------------------------------- row 9: H4, H5 and the end
            yield return HangAfter();
            HangDespawn();

            // A4: back to the street, where what is still due goes home.
            yield return Teleport(F23Street);
            yield return Tidy("floods A4");
            yield return Wait(3f);
            bool There(Tracked one) => one != null && one.Original && one.Original.activeInHierarchy;
            string Home(Tracked one, Vector3 home) =>
                !There(one) ? "gone" : $"{Vector3.Distance(one.Original.transform.position, home):F2} m off, up {one.Original.transform.up.y:F2}";
            Check("floods A4 the own car is there", car == null || There(own), $"own car there {There(own)}");
            // Both are made things: the game deletes those with their part, flood or not. M6 judges their way home.
            Info($"DATA floods A4 parked {Home(parked, parkedHome)}, barrel {Home(barrel, barrelHome)}");
            foreach (var line in _floodsSaid.Where(l => names.Any(n => l.Contains($"'{n}'")))) Info("DATA floods A4 " + line);
            var bad = lines.Where(l => !l.StartsWith("high water: begun", StringComparison.Ordinal)).ToList();
            Check("floods A4 nothing lost, nobody hidden, traffic back, no error",
                  lost == 0 && Wet.Guard.Lost == 0 && bad.Count == 0 && Wet.Townsfolk.Count == 0 && !Wet.WetTraffic.Stopped,
                  $"lost {lost}, {Wet.Townsfolk.Count} hidden, traffic held {Wet.WetTraffic.Stopped}, {bad.Count} lines {bad.FirstOrDefault()}");
            Check("floods A4 the wait for a natural disaster is as before", Math.Abs((RandomEvents.Timer?.Waited ?? 0) - waited) < 1e-6,
                  $"{waited:F4} then {RandomEvents.Timer?.Waited:F4}");
        }

        // City without waves, the weather's too.
        private IEnumerator FloodsCalm()
        {
            FloodEvent.Summon(Presser, FloodsWish(FloodSize.Medium, 0));
            ModSea.Settle(true, 10);
            yield return null;
        }
    }
}
