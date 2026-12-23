// The bigger tornados (Mode = bigger): a summoned one's whole life in real time (B130), five at once (B131), the two
// buttons (B132), frame times with five (B133, alone as Mode = fivecost), the biggest normal one and a supertornado
// against a runner, a driver and shelter (B134, B135), two players with one under a roof (B136) and pictures (B137).
// Rain and lightning have their own section. About 15 minutes.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Sky = Disasters.Storm;
using FMOD.Studio;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using UnityEngine.UI;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const double ThrownFromMost = 46;
        private bool _costDone;

        // Mode = biggertv: everything in one launch on a test PC, the frame times first, then bigger, then rain.
        private IEnumerator BiggerTv()
        {
            yield return Wait(5f);
            var start = Character().GetPlayerPosition();
            yield return Guard("B133 frame times", FiveCost(), 220f);
            yield return BigDone();
            _costDone = true;
            yield return Guard("bigger", Bigger(), 2000f);
            yield return Guard("bigger cleanup", CleanUp(start), 400f);
            Sky.Off = true;
            yield return Guard("rain", RainSection(), 450f);
        }

        private static double Bearing(double dx, double dz) => (Math.Atan2(dx, dz) * 180 / Math.PI + 360) % 360;

        private IEnumerator Bigger()
        {
            yield return Ready();
            HookLog(null);
            yield return Guard("B130 a whole summoned life", BigLife(), 340f);
            yield return BigDone();
            yield return Guard("B131 five presses", FivePresses(), 120f);
            yield return BigDone();
            yield return Guard("B132 the buttons", Buttons(), 100f);
            yield return BigDone();
            yield return Guard("B138 the two menus", TwoMenus(), 60f);
            yield return BigDone();
            if (!_costDone)
            {
                yield return Guard("B133 frame times", FiveCost(), 220f);
                yield return BigDone();
            }
            yield return Guard("B134 runs from the smallest", RunsAway(50, 20), 160f);
            yield return PlayerDone();
            yield return Guard("B134 runs from a middling one", RunsAway(78, 25), 160f);
            yield return PlayerDone();
            yield return Guard("B134 runs from the biggest", RunsAway(120, 30), 160f);
            yield return PlayerDone();
            yield return Guard("B134 stands before the biggest", StandsBefore(), 120f);
            yield return PlayerDone();
            _aimKind = TornadoKind.Super;
            try
            {
                yield return Guard("B135 runs from a super", RunsAway(260, 45), 160f);
                yield return PlayerDone();
                yield return Guard("B135 drives from a super", MovingDriver(260, 45), 150f);
                yield return DrivenDone();
                yield return Guard("B135 shelter from a super", SuperShelter(), 140f);
                yield return PlayerDone();
            }
            finally { _aimKind = TornadoKind.Normal; }
            yield return Guard("B136 two players", OneIndoors(), 150f);
            yield return PlayerDone();
            yield return Guard("B137 pictures", BigPictures(), 220f);
            yield return BigDone();
            UnhookLog();
            Check("D no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }

        private IEnumerator BigDone()
        {
            Engine.End();
            Sky.Off = true;
            _skyBack?.Invoke();
            _skyBack = null;
            RestoreClock();
            yield return PlayerDone();
        }

        // A summon button, pressed in the real menu.
        private IEnumerator PressButton(string label, string shot = null)
        {
            ShowUi(true);
            ModMenu.Open(Presser);
            yield return Wait(0.7f);
            KitProbe.OpenEntry(Presser, "Disasters");
            yield return Wait(0.3f);
            if (shot != null) yield return Shot(shot);
            KitProbe.Press(Presser, label);
            yield return Wait(0.3f);
            if (ModMenu.IsOpen(Presser)) ModMenu.Close(Presser);
        }

        // ------------------------------------------------------------------ B130

        private IEnumerator BigLife()
        {
            var w = ReadWeathers();
            Check("B130 the weathers can be read", w != null);
            if (w == null) yield break;
            yield return SetTimeAndWait(DayTime);
            w.Set(w.Calm);
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            int weather = w.Current, saved = w.Saved;
            Sky.Off = false;
            double pressed = Engine.Clock.Now;
            yield return PressButton("Summon a tornado");
            Check("B130 one tornado from the button", Engine.Vortexes.Count == 1, $"{Engine.Vortexes.Count}");
            if (Engine.Vortexes.Count != 1) yield break;
            var live = Engine.Vortexes[0];
            var plan = live.Vortex.Entry.Plan;
            Check("B130 it is a normal one, 50 to 120 m", plan.Kind == TornadoKind.Normal && plan.Height >= 49.9 && plan.Height <= 120.1,
                $"{plan.Kind} {plan.Height:F0} m");
            double storm = -1, funnel = -1, closestAt = -1, cleared = -1, gone = -1;
            float closest = float.MaxValue;
            double nextShot = 4, ending = -1, shotAt = -1;
            var phase = TornadoPhase.Gone;
            while (Engine.Clock.Now - pressed < 300 && gone < 0)
            {
                double since = Engine.Clock.Now - pressed;
                if (storm < 0 && Sky.State == StormState.Ours) storm = since;
                if (Engine.Vortexes.Count == 0) { gone = since; break; }
                if (funnel < 0 && live.Vortex.Life.FunnelVisible) funnel = since;
                if (storm >= 0 && cleared < 0 && Sky.State == StormState.None) cleared = since;
                var flat = Hip() - live.Vortex.Foot;
                flat.y = 0f;
                if (live.Vortex.Age >= 0 && flat.magnitude < closest) { closest = flat.magnitude; closestAt = since; }
                if (live.Vortex.Life.Phase != phase)
                {
                    phase = live.Vortex.Life.Phase;
                    if (phase == TornadoPhase.Dissipation && ending < 0) { ending = since; nextShot = since; }
                    Info($"DATA B130 phase {phase} at {since:F0} s");
                }
                if (shotAt < 0 && since >= nextShot)
                {
                    bool building = phase == TornadoPhase.Buildup;
                    nextShot = since + (building || ending >= 0 ? 7 : 20);
                    var foot = live.Vortex.Foot;
                    var eye = spot + Vector3.up * 14f;
                    if (ending >= 0)
                    {
                        // The town hides the ending from where the player stands: 130 m off, on the clearest side.
                        eye = foot + Flat(ClearYaw(foot, 130f)) * 130f;
                        eye.y = (Ground.Terrain(eye.x, eye.z, out var h) ? (float)h : foot.y) + 25f;
                    }
                    yield return Pin(Lifted(eye), foot + Vector3.up * (0.4f * (float)plan.Height));
                    // Held a moment, so the rain has filled in round the camera. The loop goes on watching meanwhile.
                    shotAt = since + 1.5;
                }
                else if (shotAt >= 0 && since >= shotAt)
                {
                    shotAt = -1;
                    var foot = live.Vortex.Foot;
                    yield return Shot($"bigger-life-{since:000}s-{phase}-{Vector3.Distance(new Vector3(foot.x, spot.y, foot.z), spot):F0}m");
                    Unpin();
                }
                yield return null;
            }
            Unpin();
            Info($"DATA B130 storm {storm:F0} s, funnel {funnel:F0} s, buildup {plan.Buildup:F0} s, closest {closest:F0} m at {closestAt:F0} s, " +
                 $"storm cleared {cleared:F0} s, gone {gone:F0} s after the button");
            Info($"DATA B130 buildup {plan.Buildup:F0} s, ending from {ending:F0} s to {gone:F0} s = {(ending >= 0 && gone >= 0 ? gone - ending : -1):F0} s, height {plan.Height:F0} m");
            Check("B130 the storm is on within 2 s", storm >= 0 && storm <= 2, $"{storm:F1} s");
            Check("B130 the funnel doesn't come at once", funnel > 9, $"{funnel:F1} s");
            Check("B130 a long buildup", plan.Buildup >= 25 && plan.Buildup <= 59, $"{plan.Buildup:F0} s");
            Check("B130 closest 40 to 115 s after the button", closestAt >= 40 && closestAt <= 115, $"{closestAt:F0} s");
            Check("B130 the weather clears before it is gone", cleared > 0 && cleared < gone - 3, $"cleared {cleared:F0}, gone {gone:F0} s");
            Check("B130 the whole life", gone >= 150 && gone <= 250, $"{gone:F0} s");
            yield return Wait(3f);
            Check("B130 weather and save as before", w.Current == weather && w.Saved == saved, $"weather {w.Current}/{weather}, saved {w.Saved}/{saved}");
        }

        // ------------------------------------------------------------------ B131, B132

        private IEnumerator FivePresses()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            Check("B131 most at once is 5", Settings.MostAtOnce.Value == 5, $"{Settings.MostAtOnce.Value}");
            for (int i = 0; i < 5; i++)
            {
                yield return PressButton("Summon a tornado");
                if (i == 0) yield return Shot("bigger-message");
                Check($"B131 press {i + 1} starts one", Engine.Vortexes.Count == i + 1, $"{Engine.Vortexes.Count}");
            }
            var plans = Engine.Vortexes.Select(v => v.Vortex.Entry).ToList();
            double apart = double.MaxValue, gap = double.MaxValue;
            for (int i = 0; i < plans.Count; i++)
                for (int k = i + 1; k < plans.Count; k++)
                {
                    apart = Math.Min(apart, plans[i].Plan.Path.Start.DistanceTo(plans[k].Plan.Path.Start));
                    gap = Math.Min(gap, Math.Abs(plans[i].Born + plans[i].Plan.Buildup + plans[i].Plan.Path.ArrivalAge
                        - plans[k].Born - plans[k].Plan.Buildup - plans[k].Plan.Path.ArrivalAge));
                }
            var me = Hip();
            for (int i = 0; i < plans.Count; i++)
            {
                var path = plans[i].Plan.Path;
                var from = path.Start;
                var on = path.Points[Math.Min(8, path.Points.Length - 1)];
                double dx = from.X - me.x, dz = from.Z - me.z;
                Info($"DATA B131 start {i + 1}: dx {dx:F0} dz {dz:F0}, {Math.Sqrt(dx * dx + dz * dz):F0} m away, bearing {Bearing(dx, dz):F0}, " +
                     $"heads {Bearing(on.X - from.X, on.Z - from.Z):F0}, height {plans[i].Plan.Height:F0} m");
            }
            Check("B131 starts 80 m apart", apart >= 79, $"nearest {apart:F0} m");
            Check("B131 arrivals apart", gap >= 3, $"least {gap:F1} s");
            var refusal = Engine.Refusal(Presser);
            Check("B131 the sixth is refused with the reason", refusal == "5 tornados are enough", refusal ?? "none");
            yield return PressButton("Summon a tornado", "bigger-refused");
            Check("B131 the sixth press starts nothing", Engine.Vortexes.Count == 5, $"{Engine.Vortexes.Count}");
        }

        private IEnumerator Buttons()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            yield return PressButton("Summon a tornado");
            var alone = Engine.Refusal(Presser, TornadoKind.Super);
            Check("B132 no super while others run", alone == "A supertornado must be alone", alone ?? "none");
            yield return PressButton("Summon a supertornado", "bigger-buttons-others");
            Check("B132 and the press starts nothing", Engine.Vortexes.Count == 1, $"{Engine.Vortexes.Count}");
            Engine.StopAll();
            yield return PressButton("Summon a supertornado");
            var supers = Engine.Vortexes.Where(v => !v.Vortex.Entry.EndedAt.HasValue && v.Vortex.Entry.Plan.Kind == TornadoKind.Super).ToList();
            Check("B132 a super right after Stop all", supers.Count == 1, $"{supers.Count}, {Engine.LastRefusal}");
            const string one = "One supertornado is enough";
            string normal = Engine.Refusal(Presser), super = Engine.Refusal(Presser, TornadoKind.Super);
            Check("B132 both buttons greyed while it runs", normal == one && super == one, $"{normal} / {super}");
            yield return PressButton("Summon a tornado", "bigger-buttons-super");
            Engine.End();
            yield return Frames(2);
            bool was = Settings.Supertornados.Value;
            Settings.Supertornados.Value = false;
            var off = Engine.Refusal(Presser, TornadoKind.Super);
            Settings.Supertornados.Value = was;
            Check("B132 supertornados off", off == "Supertornados are off in this world", off ?? "none");
        }

        // ------------------------------------------------------------------ B138

        // Actions only in the mods menu; every setting on the world's page, under the pause menu's Mods button.
        private IEnumerator TwoMenus()
        {
            ShowUi(true);
            ModMenu.Open(Presser);
            yield return Wait(0.7f);
            KitProbe.OpenEntry(Presser, "Disasters");
            yield return Wait(0.3f);
            var rows = KitProbe.Rows(Presser).Where(r => r.Kind != "back").ToList();
            string shown = string.Join(" | ", rows.Select(r => $"{r.Kind}:{r.Label}"));
            yield return Shot("bigger-menu");
            ModMenu.Close(Presser);
            Check("B138 the mods menu has the three actions and nothing else",
                string.Join("|", rows.Select(r => r.Label)) == "Summon a tornado|Summon a supertornado|Stop all", shown);

            var pause = UnitySingleton<UIPauseMenuCanvas>.Instance;
            var pc = LocalPcs().First();
            pause.TogglePauseMenu(pc);
            yield return Wait(1f);
            var mods = pause.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name.EndsWith("(ModdingToolkit)"));
            Check("B138 the pause menu has the Mods button", mods != null);
            if (mods == null) { pause.TogglePauseMenu(pc); yield break; }
            mods.onClick.Invoke();
            yield return Wait(1f);
            var page = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == "Mod: Disasters");
            if (page != null) page.onClick.Invoke();
            yield return Wait(1f);
            var settings = UnityEngine.Object.FindObjectsOfType<UIOptionsMenuSettingBase>().Select(r => r.name).ToList();
            string[] wanted =
            {
                "Disasters on in this world", "Tornados", "How often by themselves", "Most tornados at once", "Supertornados",
            };
            Check("B138 the world's page has every setting", wanted.All(n => settings.Contains("Row: " + n)), string.Join(" | ", settings));
            yield return Shot("bigger-settings");
            var cancel = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == "Cancel Button");
            if (cancel != null) cancel.onClick.Invoke();
            else pause.TogglePauseMenu(pc);
            yield return Wait(1f);
        }

        // ------------------------------------------------------------------ B133

        private IEnumerator FiveCost()
        {
            yield return Ready();
            var w = ReadWeathers();
            Check("B133 the weathers can be read", w != null);
            if (w == null) yield break;
            yield return SetTimeAndWait(DayTime);
            w.Set(w.Calm);
            var player = Character().GetPlayerPosition();
            _view = Flat(ClearYaw(player, 150f));
            _stage = OnGround(player + _view * 110f);
            var home = _stage;
            var right = Vector3.Cross(Vector3.up, _view);
            int vsync = QualitySettings.vSyncCount, cap = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            try
            {
                yield return Eye(110f, 78f);
                yield return Wait(5f);
                var frames = new List<float>();
                yield return FrameTimes(frames);
                float none = frames[frames.Count / 2];
                Info($"DATA B133 none: median {none:F2} ms, 95th {frames[frames.Count * 95 / 100]:F2} ms ({Screen.width}x{Screen.height})");
                float median = none;
                Sky.Off = false;
                foreach (int count in new[] { 1, 3, 5 })
                {
                    Engine.End();
                    yield return Frames(2);
                    w.Set(w.Calm);
                    for (int i = 0; i < count; i++)
                    {
                        _stage = home + right * (45f * (i - count / 2));
                        var plan = Standing(TornadoKind.Normal, 78, LookSeed + (uint)i);
                        Engine.Start(plan, plan.PlannedArrival + 5);
                    }
                    _stage = home;
                    Sky.Request();
                    Check($"B133 {count} tornados", Engine.Vortexes.Count == count, $"{Engine.Vortexes.Count}");
                    // The rain starts some 10 s after the storm.
                    yield return Wait(13f);
                    yield return FrameTimes(frames);
                    median = frames[frames.Count / 2];
                    Info($"DATA B133 {count}: median {median:F2} ms, 95th {frames[frames.Count * 95 / 100]:F2} ms, " +
                         $"longest look round {ObjectCatch.LongestScan:F1} ms");
                }
                yield return Shot("bigger-five");
                Check("B133 five cost at most 3 ms more than none", median - none <= 3f, $"{median - none:F2} ms");
                Check("B133 no look round over 3 ms", ObjectCatch.LongestScan < 3f, $"{ObjectCatch.LongestScan:F1} ms");
                int playing = Engine.Vortexes.Sum(v => Playing(v.View.Sound.Gusts) + Playing(v.View.Sound.Roar));
                foreach (var v in Engine.Vortexes)
                    Info($"DATA B133 wind of {v.Vortex.Entry.Id}: gusts {State(v.View.Sound.Gusts)}, roar {State(v.View.Sound.Roar)}");
                Check("B133 all ten wind events play", playing == 10, $"{playing}");
            }
            finally
            {
                QualitySettings.vSyncCount = vsync;
                Application.targetFrameRate = cap;
                _stage = home;
                Unpin();
            }
        }

        private static int Playing(EventInstance instance)
        {
            if (!instance.isValid()) return 0;
            instance.getPlaybackState(out var state);
            return state == PLAYBACK_STATE.PLAYING ? 1 : 0;
        }

        private static string State(EventInstance instance)
        {
            if (!instance.isValid()) return "invalid";
            instance.getPlaybackState(out var state);
            instance.isVirtual(out var silent);
            return silent ? state + " (virtual)" : state.ToString();
        }

        // Every frame of 20 seconds, sorted.
        private static IEnumerator FrameTimes(List<float> into)
        {
            into.Clear();
            float until = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                into.Add(Time.unscaledDeltaTime * 1000f);
            }
            into.Sort();
        }

        // ------------------------------------------------------------------ B134 to B136

        private IEnumerator StandsBefore()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 120, 25, 30f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            double thrownFrom = -1, pulledFrom = -1, liftedFrom = -1;
            Engine.Start(plan, _lead);
            yield return Watching(50f, () =>
            {
                seen.Look(id, 0, from);
                var one = Caught(id);
                if (Engine.Vortexes.Count > 0 && (pulledFrom < 0 && seen.Pushes > 0 || liftedFrom < 0 && seen.Lifts > 0))
                {
                    var here = Hip();
                    double axis = Catch.Distance(ObjectCatch.Twister(Engine.Vortexes[0]), new V3(here.x, here.y, here.z));
                    if (pulledFrom < 0 && seen.Pushes > 0) pulledFrom = axis;
                    if (liftedFrom < 0 && seen.Lifts > 0) liftedFrom = axis;
                }
                if (one != null && one.Throws > 0) thrownFrom = Math.Max(thrownFrom, one.ThrownHeight);
            }, () => seen.Throws > 0);
            Info($"DATA B134 stander, 120 m: first pushed {pulledFrom:F0} m from the axis, first lifted {liftedFrom:F0} m, thrown from {thrownFrom:F0} m up; {seen}");
            Check("B134 a stander is lifted by a 120 m one", seen.Lifts > 0, seen.ToString());
            Check("B134 and thrown from 45 m or less", thrownFrom >= 0 && thrownFrom <= ThrownFromMost, $"{thrownFrom:F1} m");
        }

        private IEnumerator SuperShelter()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 260, 12, 30f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            Roof(meets);
            yield return Wait(1f);
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            float highest = 0f;
            // Everything that left the ground, looked at until it has landed. The world's own things: never despawned here.
            var lifted = new Dictionary<int, Tracked>();
            Engine.Start(plan, _lead);
            yield return Watching(35f, () =>
            {
                seen.Look(id, 0, from);
                if (Engine.Vortexes.Count == 0) return;
                float ground = Engine.Vortexes[0].Vortex.Foot.y;
                foreach (var held in ObjectCatch.Entries.Values)
                {
                    if (!held.Lifted || !held.Main) continue;
                    highest = Mathf.Max(highest, held.Main.worldCenterOfMass.y - ground);
                    if (!lifted.ContainsKey(held.Id) && held.Owner)
                        lifted[held.Id] = new Tracked { Name = held.Owner.name, Original = held.Owner.gameObject, From = held.Main.position };
                }
                foreach (var one in lifted.Values) one.Look();
            });
            Check("B135 under a roof a super touches nobody", seen.Lifts == 0 && seen.Pushes == 0 && !seen.Knocked, seen.ToString());
            Info($"DATA B135 highest held thing {highest:F0} m over the foot, {ObjectCatch.Lifts} lifts");
            Check("B135 props and empty cars stay under 110 m", highest <= 110f, $"{highest:F0} m");
            var all = lifted.Values.ToList();
            Engine.StopAll();
            yield return Watch(all, 20f, () => all.All(o => !o.Now || Landed(o, out _)));
            Info($"DATA B135 {all.Count} things were lifted");
            AllLanded("B135", all);
        }

        private int LocalIdOfPlayer(int local)
        {
            uint id = IdOfPlayer(local);
            return Net.LocalPlayers.First(p => p.NetworkId == id).LocalPlayerId;
        }

        private IEnumerator OneIndoors()
        {
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            Check("B136 a second local player", join.Ok, join.Detail);
            if (!join.Ok) yield break;
            // B95's two proven spots.
            yield return Teleport(City);
            var open = Floor(new Vector3(-345.2f, 42f, -165.8f));
            var covered = Floor(new Vector3(-343.8f, 42f, -161.2f));
            for (int turn = 0; turn < 360 && !Open(covered); turn += 30) covered = Floor(open + Quaternion.Euler(0, turn, 0) * Vector3.forward * 4.8f);
            var plan = PlanOn(open, 45, 8, 1);
            for (uint seed = 2; seed <= 20 && plan == null; seed++) plan = PlanOn(open, 45, 8, seed);
            Check("B136 a plan", plan != null);
            if (plan == null) yield break;
            double lead = _lead;
            var second = Character(1);
            second.SetPlayerPositionAndRotation(covered + Vector3.up * 1.2f, second.GetPlayerRotation(), true);
            second.GetRagdollController().Wakeup(true);
            yield return Stand(open);
            Roof(covered);
            yield return Wait(1f);
            uint first = IdOfPlayer(0), other = IdOfPlayer(1);
            int outCamera = LocalIdOfPlayer(0), inCamera = LocalIdOfPlayer(1);
            Vector3 fromFirst = Hip(), fromOther = Hip(1);
            Touched outside = new Touched(), under = new Touched();
            float outClose = 0f, inClose = 0f, aloft = float.MaxValue;
            bool shot = false;
            Engine.Start(plan, lead);
            yield return Watching(30f, () =>
            {
                outside.Look(first, 0, fromFirst);
                under.Look(other, 1, fromOther);
                NearView.Views.TryGetValue(outCamera, out var a);
                NearView.Views.TryGetValue(inCamera, out var b);
                if (a != null) outClose = Mathf.Max(outClose, a.Closeness);
                if (b != null) inClose = Mathf.Max(inClose, b.Closeness);
                var one = Caught(first);
                if (a != null && one != null && one.State.State == PlayerState.Lifted) aloft = Mathf.Min(aloft, a.Closeness);
                if (!shot && one != null && one.State.State == PlayerState.Lifted) { shot = true; StartCoroutine(Shot("bigger-split")); }
            });
            Check("B136 the one in the open is taken", outside.Lifts > 0, outside.ToString());
            Check("B136 the one under a roof is not", under.Lifts == 0 && under.Pushes == 0 && !under.Knocked, under.ToString());
            Check("B136 fog and shake only outside", outClose > 0.5f && inClose < 0.05f, $"outside {outClose:F2}, under the roof {inClose:F2}");
            Check("B136 no fog blink in the air", aloft < float.MaxValue && aloft > 0.5f, $"least {(aloft < float.MaxValue ? aloft : -1):F2}");
        }

        // ------------------------------------------------------------------ B137

        private IEnumerator BigPictures()
        {
            yield return Ready();
            var w = ReadWeathers();
            Check("B137 the weathers can be read", w != null);
            if (w == null) yield break;
            yield return Teleport(City);
            var player = Character().GetPlayerPosition();
            _view = Flat(ClearYaw(player, 150f));
            _stage = OnGround(player + _view * 100f);
            Sky.Off = false;
            yield return SetTimeAndWait(DayTime);
            w.Set(w.Storm);
            yield return Wait(12f);
            var normal = new[] { 43.0, 78.0, 120.0 };
            foreach (float distance in new[] { 125f, 200f, 300f })
            {
                // The fog goes by the player's distance, so the player stands where the picture is taken from.
                var from = OnGround(_stage - _view * distance);
                Character().SetPlayerPositionAndRotation(from + Vector3.up * 1.5f, Character().GetPlayerRotation(), true);
                yield return Wait(3f);
                foreach (double height in new[] { 43.0, 78.0, 120.0, 128.0, 208.0, 260.0 })
                    yield return Picture($"bigger-day-{height:F0}m-at{distance:F0}", normal.Contains(height), height, distance);
            }
            Engine.End();
            yield return SetTimeAndWait(NightTime);
            foreach (float distance in new[] { 125f, 200f, 300f })
            {
                var from = OnGround(_stage - _view * distance);
                Character().SetPlayerPositionAndRotation(from + Vector3.up * 1.5f, Character().GetPlayerRotation(), true);
                yield return Wait(3f);
                yield return Picture($"bigger-night-78m-at{distance:F0}", true, 78, distance);
                yield return Picture($"bigger-night-208m-at{distance:F0}", false, 208, distance);
            }
            Unpin();
        }

        private IEnumerator Picture(string name, bool normal, double height, float distance)
        {
            var plan = Standing(normal ? TornadoKind.Normal : TornadoKind.Super, height);
            Engine.End();
            yield return Frames(2);
            yield return Eye(distance, (float)height);
            Engine.Start(plan, plan.PlannedArrival + 5);
            Sky.Request();
            yield return Wait(1.5f);
            yield return Shot(name);
        }
    }
}
