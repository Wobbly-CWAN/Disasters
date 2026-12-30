// The bigger, farther-reaching tornados (Mode = bigger, or biggertv with the frame times first and the rain after):
// on by default (B160), how far it reaches players, things and cars (B161), the wind zone (B162), shakes and bangs
// (B163), a live change through the config command (B164), a mix of five (B132), a building beside the player (B169),
// frame times with five normal and five supers (B133), a super against a runner, a driver and shelter (B134, B135),
// the far wind sound (B167), the menus (B138), pictures of supers from near and far (B137) and the ending (B166).
// A super behind a normal one (B175), our lightning (B176), switched off mid-tornado (B170), wind in town (B174).
// About 25 minutes.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Disasters;
using Sky = Disasters.Storm;
using FMOD.Studio;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using UnityEngine.UI;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const double ThrownFromMost = 46;
        private bool _defaultChecked;
        private int _mostLitter;
        private PatchGroup _shakeHook;
        private static float _shaken;
        private static int _shakes;

        // Mode = biggertv: everything in one launch: on by default first, before anything writes a setting, then the frame
        // times, bigger and rain.
        private IEnumerator BiggerTv()
        {
            yield return Wait(5f);
            var start = Character().GetPlayerPosition();
            yield return Guard("B160 on by default", OnByDefault(), 40f);
            yield return Guard("bigger", Bigger(), 1900f);
            yield return Guard("bigger cleanup", CleanUp(start), 400f);
        }

        // Mode = playtest: what is new in the playtest candidate, most important first; Only picks the sections. Rooms are off
        // except in their own section and in B133's last group, so a fault there doesn't blur the rest.
        private IEnumerator Playtest()
        {
            yield return Wait(5f);
            var start = Character().GetPlayerPosition();
            Tuning.Rooms = 0;
            yield return Ready();
            HookLog(null);
            yield return Guard("B161 reach of a 440 m super", Reach(TornadoKind.Super, 440, 7, 132, 308, 132, 242), 230f);
            yield return BigDone();
            yield return Guard("B133 frame times", CityCost(), 520f);
            yield return BigDone();
            yield return Guard("B199 the warning", WarningSection(), 260f);
            Tuning.Warning = 0;
            yield return BigDone();
            yield return Guard("B195 sirens", SirensSection(), 200f);
            yield return BigDone();
            yield return Guard("longer", LongerSection(), 330f);
            yield return Guard("B138 the menus", TwoMenus(), 90f);
            Check("D no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            UnhookLog();
            yield return Guard("dust", DustSection(), 700f);
            Tuning.Rooms = 0;
            yield return CleanUp(start);
            yield return Guard("rooms", RoomsSection(), 1100f);
            yield return CleanUp(start);
            HookLog(null);
            // The clean-ups switch Disasters off again; without this the tornado is stopped after a second.
            yield return Ready();
            _aimKind = TornadoKind.Super;
            try
            {
                yield return Guard("B152 a super throws a car with its driver", SuperThrownDriver(), 220f);
                yield return DrivenDone();
            }
            finally { _aimKind = TornadoKind.Normal; }
            UnhookLog();
            Check("D no exception from the mod, at the end", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }

        private IEnumerator CityCost()
        {
            yield return Teleport(City);
            yield return Wait(5f);
            yield return FiveCost();
        }

        private IEnumerator Bigger()
        {
            if (!_defaultChecked) yield return Guard("B160 on by default", OnByDefault(), 40f);
            yield return Ready();
            HookLog(null);
            yield return Guard("B161 reach of a 440 m super", Reach(TornadoKind.Super, 440, 7, 132, 308, 132, 242), 230f);
            yield return BigDone();
            yield return Guard("B199 the warning", WarningSection(), 260f);
            Tuning.Warning = 0;
            yield return BigDone();
            yield return Guard("B161 reach of a 78 m one", Reach(TornadoKind.Normal, 78, 4, 39, 117, 39, 94), 140f);
            yield return BigDone();
            yield return Guard("B162 wind zone", BigWindZone(), 90f);
            yield return BigDone();
            yield return Guard("B174 wind in town", TownWind(), 110f);
            yield return BigDone();
            yield return Guard("B163 shakes and bangs", ShakesAndBangs(), 110f);
            yield return BigDone();
            yield return Guard("B164 a change while it runs", LiveChange(), 90f);
            yield return BigDone();
            yield return Guard("B195 sirens", SirensSection(), 200f);
            yield return BigDone();
            // First, as the newest and riskiest: a super's high throw of a player and of a car with its driver.
            _aimKind = TornadoKind.Super;
            try
            {
                yield return Guard("B151 a super throws a player high", SuperThrow(), 200f);
                yield return PlayerDone();
                yield return Guard("B152 a super throws a car with its driver", SuperThrownDriver(), 220f);
                yield return DrivenDone();
            }
            finally { _aimKind = TornadoKind.Normal; }
            yield return Guard("B169 beside a building", BesideBuilding(), 110f);
            yield return BigDone();
            yield return Guard("B132 a mix of five", Mix(), 100f);
            yield return BigDone();
            yield return Guard("B170 switched off mid-tornado", SwitchedOffAloft(), 120f);
            Settings.Active.Value = true;
            yield return BigDone();
            yield return Guard("B133 frame times", FiveCost(), 360f);
            yield return BigDone();
            _aimKind = TornadoKind.Super;
            try
            {
                yield return Guard("B135 runs from a super", RunsAway(440, 45), 160f);
                yield return PlayerDone();
                yield return Guard("B135 drives from a super", MovingDriver(440, 45), 150f);
                yield return DrivenDone();
            }
            finally { _aimKind = TornadoKind.Normal; }
            yield return Guard("B167 the wind far off", FarSound(), 60f);
            yield return BigDone();
            yield return Guard("B137 pictures", BigPictures(), 190f);
            yield return BigDone();
            yield return Guard("B175 a super behind a normal one", Both(), 90f);
            yield return BigDone();
            yield return Guard("B176 our lightning", BoltPicture(), 200f);
            yield return BigDone();
            yield return Guard("B166 the ending", Ending(), 100f);
            yield return BigDone();
            UnhookLog();
            Check("D no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            // Last: what still shelters, now that a roof's edge doesn't. The test's own roof (3 m in), then the game's rooms and caves.
            _aimKind = TornadoKind.Super;
            try
            {
                yield return Guard("shelter B135 from a super", SuperShelter(), 140f);
                yield return PlayerDone();
            }
            finally { _aimKind = TornadoKind.Normal; }
            yield return Guard("indoors all places", IndoorsSection(), 800f);
        }

        private IEnumerator BigDone()
        {
            Engine.End();
            Sky.Off = true;
            _skyBack?.Invoke();
            _skyBack = null;
            RestoreClock();
            _shakeHook?.Harmony.UnpatchSelf();
            _shakeHook = null;
            if (Tuning.Drag != 1) Configure("drag", "1");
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
            // A greyed summon row opens no page, so there is no Start then.
            KitProbe.Press(Presser, "Start");
            yield return Wait(0.3f);
            if (ModMenu.IsOpen(Presser)) ModMenu.Close(Presser);
        }

        // ------------------------------------------------------------------ B160

        // A world nobody has touched: on, and loading it wrote no file of the mod's.
        private IEnumerator OnByDefault()
        {
            _defaultChecked = true;
            var here = new Outcome();
            yield return Until(() => Settings.ActiveHere, 20f, here);
            Check("B160 on in a world with no stored value", here.Ok && Settings.Active.Value, $"value {Settings.Active.Value}, here {Settings.ActiveHere}");
            var copy = ModSaves.BackupMyWorld(this, "self-test on by default");
            var files = copy == null ? null : Directory.GetFiles(copy, "*disasters*.cfg", SearchOption.AllDirectories);
            Check("B160 loading wrote no settings file of the mod's", files != null && files.Length == 0,
                  copy == null ? "the slot couldn't be copied" : string.Join(", ", files));
        }

        // ------------------------------------------------------------------ shared

        // A tornado at full size on a straight line: it starts this far from the spot, on the side "from", and crosses it.
        // At a speed near zero it stands there.
        private static TornadoPlan Approach(TornadoKind kind, double height, Vector3 spot, Vector3 from, double off, double speed)
        {
            var values = TornadoPlan.Natural(LookSeed, kind, new Point2(spot.x, spot.z), Ground.Terrain, height).Values();
            values.Speed = speed;
            values.Growth = 1;
            values.Life = 600;
            values.Dissipation = 60;
            values.Arrival = off / speed;
            // The points must be 20 m apart, as a path's own samples are.
            var points = new List<Point2>();
            for (double d = off; d > -100; d -= 20) points.Add(new Point2(spot.x + from.x * d, spot.z + from.z * d));
            return TornadoPlan.FromValues(values, points.ToArray());
        }

        private const double Still = 0.001;

        private static double FromAxis(Vector3 at) =>
            Catch.Distance(ObjectCatch.Twister(Engine.Vortexes[0]), new V3(at.x, at.y, at.z));

        private static float HipSpeed()
        {
            var v = Character().GetHipRigidbody().velocity;
            v.y = 0;
            return v.magnitude;
        }

        // The toolkit's own "config disasters <name> <value>", as the console runs it.
        private static bool Configure(string name, string value)
        {
            var type = AccessTools.TypeByName("ModdingToolkit.ConfigCommand");
            var run = type == null ? null : AccessTools.Method(type, "Run");
            if (run == null) return false;
            run.Invoke(null, new object[] { new[] { "disasters", name, value } });
            return true;
        }

        private IEnumerator NearThings(Vector3 spot, List<Tracked> props, List<Tracked> cars)
        {
            for (int i = 0; i < 4; i++)
                yield return Spawn(Barrel, OnGround(spot + BarrelSpots[i], 1f), props, "barrel " + i);
            var car = VehicleAddress(PlainCar);
            Check("a car to copy", car != null);
            for (int i = 0; car != null && i < 2; i++)
                yield return Spawn(car, OnGround(spot + CarSpots[i], 1f), cars, "car " + i);
        }

        // Within 15 % of the designed distance.
        private void Near(string what, double got, double wanted) =>
            Check(what, got >= 0.85 * wanted && got <= 1.15 * wanted, got < 0 ? $"never (wanted {wanted:F0} m)" : $"{got:F0} m, wanted {wanted:F0} m");

        // ------------------------------------------------------------------ B161

        // A player, barrels and parked cars stand still; it comes to them. The distances are from its axis.
        private IEnumerator Reach(TornadoKind kind, double height, double speed, double lift, double drag, double thingLift, double thingDrag)
        {
            string id = $"B161 {height:F0} m";
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            var props = new List<Tracked>();
            var cars = new List<Tracked>();
            yield return NearThings(spot, props, cars);
            var all = props.Concat(cars).ToList();
            yield return Settle(all);
            // The super comes from the north: there the drag takes the player across the street and against the TV studio's
            // front, under its ledge, where it once stopped.
            var from = kind == TornadoKind.Super ? Vector3.forward : Flat(ClearYaw(spot, 150f));
            double off = 1.35 * drag;
            var plan = Approach(kind, height, spot, from, off, speed);
            uint player = IdOfPlayer(0);
            var start = Hip();
            var seen = new Touched();
            double pushedAt = -1, tugAt = -1, liftedAt = -1, thrownFrom = -1;
            float fast = 0f, nextTrace = 0f;
            var held = new Dictionary<Tracked, double>();
            var up = new Dictionary<Tracked, double>();
            float fell = 0f;
            void Falling()
            {
                foreach (var thing in cars)
                {
                    var body = thing.Now ? thing.Now.GetComponentInChildren<Rigidbody>() : null;
                    if (body) fell = Mathf.Max(fell, -body.velocity.y);
                }
            }
            int liftShot = 0;
            float nextShot = 0f;
            Engine.Start(plan, 2);
            yield return Watching((float)(off / speed) + 20f, () =>
            {
                Falling();
                seen.Look(player, 0, start);
                if (Engine.Vortexes.Count == 0) return;
                double d = FromAxis(Hip());
                if (pushedAt < 0 && seen.Pushes > 0) pushedAt = d;
                if (liftedAt < 0 && seen.Lifts > 0) liftedAt = d;
                if (kind == TornadoKind.Super && seen.Lifts > 0 && liftShot < 5 && Time.time >= nextShot)
                {
                    nextShot = Time.time + 1.5f;
                    StartCoroutine(Shot($"lift-{liftShot++}"));
                }
                // Outside the drag only a gust moves anyone, so there it doesn't count; inside, a gust that happens to blow
                // must not hide the drag, which begins at 2.5 m/s.
                double ring = Catch.PullRadius(CatchKind.Player, ObjectCatch.Twister(Engine.Vortexes[0]));
                fast = seen.Lifts == 0 && (Engine.Vortexes[0].Vortex.Gust < 0.05 || d <= ring) && HipSpeed() >= 2.4f ? fast + Time.deltaTime : 0f;
                if (seen.Lifts == 0 && d <= ring && Time.time >= nextTrace)
                {
                    nextTrace = Time.time + 2f;
                    var head = Hip() + Vector3.up;
                    Info($"DATA {id} trace: axis {d:F0} m, speed {HipSpeed():F1}, gust {Engine.Vortexes[0].Vortex.Gust:F2}, at {Hip()}, roof {Ground.RoofRays(head, Character().transform)} of 5, " +
                         $"open sides {Ground.OpenSides(head, Character().transform)}, {(Caught(player)?.State.Sheltered == true ? "sheltered" : "not sheltered")}");
                }
                if (tugAt < 0 && fast >= 0.4f) tugAt = d;
                var one = Caught(player);
                if (one?.State.State == PlayerState.Lifted && Time.time >= nextTrace)
                {
                    nextTrace = Time.time + 1f;
                    Info($"DATA {id} climb: {Engine.Clock.Now - one.State.LiftedAt:F1} s, at {Hip()}, speed {HipSpeed():F1}, something in the way {one.State.Way?.Busy}");
                }
                if (one != null && one.Throws > 0) thrownFrom = Math.Max(thrownFrom, one.ThrownHeight);
                foreach (var thing in all)
                {
                    thing.Look();
                    if (!thing.Now) continue;
                    if (thing.Held && !held.ContainsKey(thing)) held[thing] = FromAxis(thing.Last);
                    if (thing.Lifted && !up.ContainsKey(thing)) up[thing] = FromAxis(thing.Last);
                }
            }, () => seen.Throws > 0 && all.All(t => up.ContainsKey(t)));
            Info($"DATA {id}: player first pushed {pushedAt:F0} m, dragged from {tugAt:F0} m, lifted {liftedAt:F0} m, thrown from {thrownFrom:F0} m up; {seen}");
            foreach (var thing in all)
                Info($"DATA {id} {thing.Name}: first held {(held.TryGetValue(thing, out var h) ? h : -1):F0} m, lifted {(up.TryGetValue(thing, out var u) ? u : -1):F0} m");
            Near($"{id} a standing player is dragged from", tugAt, drag);
            Near($"{id} a standing player is lifted at", liftedAt, lift);
            // A super throws at 100 to 140 m, also from under the ledge this one lifts them beneath.
            Check($"{id} and thrown from the right height", kind == TornadoKind.Super ? thrownFrom >= 98 && thrownFrom <= 142 : thrownFrom <= ThrownFromMost, $"{thrownFrom:F1} m");
            foreach (var group in new[] { (Name: "barrels", Things: props), (Name: "parked cars", Things: cars) })
            {
                double lifted = group.Things.Where(up.ContainsKey).Select(t => up[t]).DefaultIfEmpty(-1).Max();
                double first = group.Things.Where(held.ContainsKey).Select(t => held[t]).DefaultIfEmpty(-1).Max();
                Near($"{id} {group.Name} are lifted at", lifted, thingLift);
                Check($"{id} {group.Name} are taken inside their drag", first > 0 && first <= 1.15 * thingDrag, $"{first:F0} m, drag {thingDrag:F0} m");
            }
            Engine.StopAll();
            yield return Watch(all, 25f, () => { Falling(); return all.All(o => !o.Now || Landed(o, out _)); });
            AllLanded(id, all);
            Check($"{id} parked cars never fall faster than 37.6 m/s", fell <= 37.6f, $"{fell:F1} m/s");
            Check($"{id} nothing falls through", all.All(o => o.Below > -3f), $"lowest {all.Min(o => o.Below):F1} m; {string.Join("; ", all.Where(o => o.Deep != null).Select(o => o.Deep))}");
            yield return LetGo(id, 100f);
        }

        // ------------------------------------------------------------------ B162

        // Outside the drag of a 78 m one (117 m), inside its wind zone (273 m).
        private IEnumerator BigWindZone()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            var props = new List<Tracked>();
            var cars = new List<Tracked>();
            yield return NearThings(spot, props, cars);
            var all = props.Concat(cars).ToList();
            yield return Settle(all);
            var from = Flat(ClearYaw(spot, 150f));
            var plan = Approach(TornadoKind.Normal, 78, spot, from, 170, Still);
            uint player = IdOfPlayer(0);
            var start = Hip();
            var seen = new Touched();
            WindPush.Shoved = WindPush.Rocked = WindPush.Swung = 0;
            var tilted = new Dictionary<Tracked, float>();
            WindPush.LongestMs = 0;
            // Seen from behind the player, toward the things and the tornado, every 7 s.
            yield return Pin(spot - from * 9f + Vector3.up * 5f, spot + from * 12f + Vector3.up);
            Engine.Start(plan, 2);
            float began = Time.time;
            int shot = 0;
            Info("DATA B162 from the axis: " + string.Join(", ", all.Where(t => t.Now).Select(t => $"{t.Name} {FromAxis(t.Now.transform.position):F0} m")) + $"; player {FromAxis(Hip()):F0} m");
            yield return Watching(35f, () =>
            {
                seen.Look(player, 0, start);
                foreach (var thing in all)
                {
                    thing.Look();
                    if (thing.Now) tilted[thing] = Mathf.Max(tilted.TryGetValue(thing, out var most) ? most : 0f, Vector3.Angle(thing.Now.transform.up, Vector3.up));
                }
                if (shot < 5 && Time.time - began >= 2f + 7f * shot) StartCoroutine(Shot($"wind-{shot++}"));
            });
            Unpin();
            Info($"DATA B162 player ended {(Hip() - start).magnitude:F1} m from the start");
            Info($"DATA B162 {WindPush.Shoved} shoved, {WindPush.Rocked} rocked, {WindPush.Swung} swung, longest look {WindPush.LongestMs:F2} ms, player {seen}; " +
                 string.Join(", ", all.Select(t => $"{t.Name} moved {t.Moved:F1} m, tilted {(tilted.TryGetValue(t, out var tilt) ? tilt : 0f):F0}")));
            Check("B162 most loose things move over 2 m", props.Count(t => t.Moved > 2f) >= 3, $"{props.Count(t => t.Moved > 2f)} of {props.Count}");
            Check("B162 the parked cars rock and stay", WindPush.Rocked > 0 && cars.All(t => t.Moved < 2f && tilted[t] < 45f), $"{WindPush.Rocked} rocked");
            Check("B162 a look for them is under 2 ms", WindPush.LongestMs < 2, $"{WindPush.LongestMs:F2} ms");
            Check("B162 it lifts nothing", all.All(t => !t.Lifted), string.Join(", ", all.Where(t => t.Lifted).Select(t => t.Name)));
            Check("B162 and lifts nobody", seen.Lifts == 0 && !seen.Knocked, seen.ToString());
        }

        // ------------------------------------------------------------------ B174

        // The same wind zone in town, where traffic and things that stay are all round: the world's own things move too.
        private IEnumerator TownWind()
        {
            // Away and back: earlier tornados threw the parked cars about, and they come back with their chunk.
            yield return Teleport(new Vector3(-729.71f, 12.64f, -536.91f));
            yield return Teleport(City);
            yield return Wait(5f);
            var spot = Character().GetPlayerPosition();
            var near = new Dictionary<Rigidbody, Vector3>();
            foreach (var c in Physics.OverlapSphere(spot, 90f, ~0, QueryTriggerInteraction.Ignore))
            {
                var body = c ? c.attachedRigidbody : null;
                if (body && !body.isKinematic && !body.GetComponentInParent<PlayerCharacter>() && body.GetComponentInParent<WorldDynamicObject>() && !near.ContainsKey(body))
                    near[body] = body.position;
            }
            foreach (var v in ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles()))
            {
                if (!v || !v.gameObject.activeInHierarchy || Vector3.Distance(v.transform.position, spot) > 90f) continue;
                var owner = v.GetWorldDynamicObject();
                var body = v.GetComponent<Rigidbody>();
                if (!owner || !body) continue;
                Info($"DATA B174 car {v.name} {Vector3.Distance(v.transform.position, spot):F0} m off: " +
                     $"{Candidates.Judge(owner, body, v, Jobs.Now(), Engine.Clock.Now)}, roofed {Candidates.Roofed(owner, body, Engine.Clock.Now)}, kinematic {body.isKinematic}");
            }
            var from = Flat(ClearYaw(spot, 150f));
            var plan = Approach(TornadoKind.Normal, 78, spot, from, 150, Still);
            uint player = IdOfPlayer(0);
            var start = Hip();
            var seen = new Touched();
            WindPush.Shoved = WindPush.Rocked = WindPush.Swung = 0;
            WindPush.LongestMs = 0;
            WindPush.Names = new List<string>();
            yield return Pin(spot - from * 9f + Vector3.up * 7f, spot + from * 12f + Vector3.up);
            Engine.Start(plan, 2);
            _mostLitter = 0;
            float lastShot = -9f;
            int shot = 0;
            yield return Watching(35f, () =>
            {
                seen.Look(player, 0, start);
                _mostLitter = Math.Max(_mostLitter, WindLitter.Shown);
                // While it gusts: between gusts there is nothing to see.
                if (shot >= 5 || Time.time - lastShot < 3f || Engine.Vortexes.Count == 0 || Engine.Vortexes[0].Vortex.Gust < 0.25) return;
                lastShot = Time.time;
                StartCoroutine(Shot($"town-{shot++}"));
            });
            Unpin();
            Info($"DATA B174 player {seen}, ended {(Hip() - start).magnitude:F1} m from the start; " + string.Join(", ", near.Where(n => n.Key && (n.Key.position - n.Value).magnitude > 0.5f)
                .Select(n => $"{n.Key.name} at {FromAxis(n.Value):F0} m moved {(n.Key.position - n.Value).magnitude:F1} m")));
            Info("DATA B174 taken: " + string.Join(", ", WindPush.Names.GroupBy(n => n).Select(g => $"{g.Key} x{g.Count()}")));
            WindPush.Names = null;
            int busy = WindPush.Shoved + WindPush.Rocked + WindPush.Swung;
            int moved = near.Count(n => n.Key && (n.Key.position - n.Value).magnitude > 0.5f);
            Info($"DATA B174 town: {WindPush.Shoved} shoved, {WindPush.Rocked} rocked, {WindPush.Swung} swung, litter {_mostLitter} at most, {moved} of {near.Count} loose bodies near moved over 0.5 m, longest look {WindPush.LongestMs:F2} ms ({WindPush.Longest})");
            // Nearly all that is loose here stands indoors, so cars, doors and swings count, and the litter.
            Check("B174 the wind moves things in town", busy >= 5 && _mostLitter > 0, $"{busy} things, litter {_mostLitter}");
            Check("B174 a look for them is under 2 ms", WindPush.LongestMs < 2, $"{WindPush.LongestMs:F2} ms");
        }

        // ------------------------------------------------------------------ B163

        // The game's own call, under the toolkit's: that one is small enough to be inlined past a patch. The game's own
        // shakes are stronger than any of the mod's.
        private static void Shook(CameraShakeSettings __0)
        {
            if (__0.pow > 0.4f) return;
            _shakes++;
            _shaken += __0.duration + __0.buildUpTime;
        }

        // 30 m from a standing 78 m one for a minute, taken and thrown as it comes.
        private IEnumerator ShakesAndBangs()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            _shakeHook = ModPatches.Group(this, "test count shakes " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerController), "ShakeCamera", typeof(CameraShakeSettings)),
                postfix: new HarmonyMethod(typeof(SelfTest), nameof(Shook))));
            Check("B163 the shake count patch applies", _shakeHook.Active, _shakeHook.Error);
            _shaken = 0f;
            _shakes = 0;
            Bangs.Hits = Bangs.Loose = Bangs.Bigs = Bangs.MostAtOnce = 0;
            Engine.Start(Approach(TornadoKind.Normal, 78, spot, Flat(ClearYaw(spot, 100f)), 30, Still), 2);
            float began = Time.time;
            yield return Wait(60f);
            float took = Time.time - began;
            Info($"DATA B163 {_shakes} shakes, {_shaken:F1} s of {took:F0} s; bangs {Bangs.Hits} hits, {Bangs.Loose} loose, {Bangs.Bigs} big, {Bangs.MostAtOnce} at most together");
            Check("B163 shakes at most 20 % of the time", _shakes > 0 && _shaken <= 0.2f * took, $"{_shaken:F1} of {took:F0} s in {_shakes}");
            Check("B163 it bangs close by", Bangs.Hits + Bangs.Loose + Bangs.Bigs > 0, $"{Bangs.Hits + Bangs.Loose + Bangs.Bigs}");
            Check("B163 never more than 8 bangs together", Bangs.MostAtOnce <= 8, $"{Bangs.MostAtOnce}");
        }

        // ------------------------------------------------------------------ B164

        // 170 m off: only gusts (under 4 m/s) at drag 1, dragged at drag 2. The tornado stands 5 m higher up the hill.
        private IEnumerator LiveChange()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            Engine.Start(Approach(TornadoKind.Normal, 78, spot, Flat(ClearYaw(spot, 150f)), 170, Still), 2);
            yield return Wait(1f);
            float before = 0f, after = 0f;
            double radius = Catch.PullRadius(CatchKind.Player, ObjectCatch.Twister(Engine.Vortexes[0]));
            yield return Watching(8f, () => before = Mathf.Max(before, HipSpeed()));
            Check("B164 the config command is there", Configure("drag", "2"));
            yield return Wait(0.5f);
            double wider = Catch.PullRadius(CatchKind.Player, ObjectCatch.Twister(Engine.Vortexes[0]));
            yield return Watching(8f, () => after = Mathf.Max(after, HipSpeed()));
            Check("B164 drag 2 doubles a running tornado's radius", Math.Abs(wider - 2 * radius) < 1, $"{radius:F0} to {wider:F0} m");
            Check("B164 and drags the player it did not reach", before < 4f && after > 5f, $"fastest {before:F1} m/s before, {after:F1} after");
            Configure("drag", "1");
            Check("B164 and back to 1", Tuning.Drag == 1, $"{Tuning.Drag}");
        }

        // ------------------------------------------------------------------ B169

        private IEnumerator BesideBuilding()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            var from = Flat(ClearYaw(spot, 150f));
            var side = Vector3.Cross(Vector3.up, from);
            _roof = new GameObject("DisastersSelfTest house") { layer = LayerMask.NameToLayer("Building") };
            _roof.transform.position = Floor(spot + side * 9f) + Vector3.up * 6f;
            ModInterop.AddComponent<BoxCollider>(_roof).size = new Vector3(8f, 12f, 8f);
            var inside = _roof.GetComponent<BoxCollider>().bounds;
            inside.Expand(-0.8f);
            uint player = IdOfPlayer(0);
            var start = Hip();
            var seen = new Touched();
            int within = 0;
            Engine.Start(Approach(TornadoKind.Normal, 78, spot, from, 150, 4), 2);
            yield return Watching(55f, () =>
            {
                seen.Look(player, 0, start);
                if (inside.Contains(Hip())) within++;
            }, () => seen.Throws > 0);
            Check("B169 beside a building the player is lifted", seen.Lifts > 0, seen.ToString());
            Check("B169 and never ends up inside it", within == 0, $"{within} frames inside");
        }

        // ------------------------------------------------------------------ B170

        private IEnumerator SwitchedOffAloft()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 78, 10, 30f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            var from = Hip();
            Engine.Start(plan, _lead);
            var high = new Outcome();
            yield return Until(() => Hip().y - from.y >= 8f, 40f, high);
            Check("B170 the player is up", high.Ok, $"{Hip().y - from.y:F1} m");
            Settings.Active.Value = false;
            yield return Wait(1.5f);
            Check("B170 switched off: every tornado is ending and nothing is held", SwitchedOff(), Held());
            var gone = new Outcome();
            yield return Until(() => Engine.Vortexes.Count == 0, 12f, gone);
            Check("B170 and gone soon after", gone.Ok, $"{Engine.Vortexes.Count} left");
            yield return StandsUp("B170");
            Settings.Active.Value = true;
            var back = new Outcome();
            yield return Until(() => Settings.ActiveHere, 10f, back);
            Check("B170 the mod is on again", back.Ok);
        }

        // ------------------------------------------------------------------ B132

        private IEnumerator Mix()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            string[] order = { SummonPages.NormalName, SummonPages.SuperName, SummonPages.NormalName, SummonPages.SuperName, SummonPages.NormalName };
            for (int i = 0; i < order.Length; i++)
            {
                yield return PressButton(order[i]);
                Check($"B132 press {i + 1} ({order[i]}) starts one", Engine.Vortexes.Count == i + 1, $"{Engine.Vortexes.Count}, {Engine.LastRefusal}");
            }
            int supers = Engine.Vortexes.Count(v => v.Vortex.Entry.Plan.Kind == TornadoKind.Super);
            Check("B132 two supers among three normal ones", supers == 2 && Engine.Vortexes.Count == 5, $"{supers} of {Engine.Vortexes.Count}");
            const string full = "5 tornados are enough";
            string normal = Engine.Refusal(Presser), super = Engine.Refusal(Presser, TornadoKind.Super);
            Check("B132 both buttons refused at five", normal == full && super == full, $"{normal} / {super}");
            yield return PressButton(SummonPages.SuperName, "bigger-refused");
            Check("B132 a sixth press starts nothing", Engine.Vortexes.Count == 5, $"{Engine.Vortexes.Count}");
            Engine.End();
            yield return Frames(2);
            bool was = Settings.Supertornados.Value;
            Settings.Supertornados.Value = false;
            var off = Engine.Refusal(Presser, TornadoKind.Super);
            Settings.Supertornados.Value = was;
            Check("B132 supertornados off", off == "Supertornados are off in this world", off ?? "none");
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
                float median = none, slow = 0f;
                Sky.Off = false;
                Bangs.MostAtOnce = 0;
                foreach (var (kind, count, rooms) in new[] { (TornadoKind.Normal, 5, false), (TornadoKind.Super, 1, false), (TornadoKind.Super, 5, false), (TornadoKind.Normal, 5, true) })
                {
                    double roomsWere = Tuning.Rooms;
                    if (rooms) Tuning.Rooms = 1;
                    Engine.End();
                    yield return Frames(2);
                    w.Set(w.Calm);
                    bool super = kind == TornadoKind.Super;
                    // Far enough off to see all of a 440 m one.
                    if (super) yield return Eye(450f, 440f);
                    // The same view without a tornado, just before and just after: only against that does the cost count.
                    yield return Wait(4f);
                    yield return FrameTimes(frames);
                    float before = frames[frames.Count / 2], beforeHigh = frames[frames.Count * 95 / 100];
                    for (int i = 0; i < count; i++)
                    {
                        _stage = home + right * ((super ? 150f : 45f) * (i - count / 2));
                        var plan = Standing(kind, super ? 440 : 78, LookSeed + (uint)i);
                        Engine.Start(plan, plan.PlannedArrival + 5);
                    }
                    _stage = home;
                    Sky.Request();
                    WindPush.LongestMs = 0;
                    WindPush.Over = 0;
                    string what = $"{count} {(super ? "supers" : "tornados")}{(rooms ? " with rooms on" : "")}";
                    Check($"B133 {what}", Engine.Vortexes.Count == count, $"{Engine.Vortexes.Count}");
                    // The rain starts some 10 s after the storm.
                    yield return Wait(13f);
                    long rays = Rooms.Rays;
                    float counted = Time.realtimeSinceStartup;
                    yield return FrameTimes(frames);
                    if (rooms) Info($"DATA B252 {what}: {(Rooms.Rays - rays) / Math.Max(1f, Time.realtimeSinceStartup - counted):F0} room rays a second, {Rooms.Tiles} tiles held");
                    float high = frames[frames.Count * 95 / 100], with = frames[frames.Count / 2];
                    Info($"DATA B133 {what}: median {frames[frames.Count / 2]:F2} ms, 95th {high:F2} ms, longest look round {ObjectCatch.LongestScan:F1} ms, longest wind look {WindPush.LongestMs:F2} ms ({WindPush.Longest})");
                    Check($"B133 {what}: a wind step is under 2 ms", WindPush.LongestMs < 2, $"{WindPush.LongestMs:F2} ms, {WindPush.Longest}");
                    if (!super && !rooms)
                    {
                        median = frames[frames.Count / 2];
                        slow = high;
                        yield return Shot("bigger-five");
                        // The game gives the gusts two voices, so only the two nearest have them.
                        int roar = Engine.Vortexes.Sum(v => Playing(v.View.Sound.Roar)), gusts = Engine.Vortexes.Sum(v => Playing(v.View.Sound.Gusts));
                        foreach (var v in Engine.Vortexes)
                            Info($"DATA B133 wind of {v.Vortex.Entry.Id}: gusts {State(v.View.Sound.Gusts)}, roar {State(v.View.Sound.Roar)}");
                        Check("B133 the roar on all five, the gusts on two", roar == 5 && gusts == 2, $"roar {roar}, gusts {gusts}");
                        int rumble = Engine.Vortexes.Count(v => OwnSounds.Playing(v.View.Sound.Rumble));
                        Check("B189 the rumble on three of them", rumble == 3, $"{rumble}");
                        Info("DATA B189 " + Sirens.Debug());
                        Info("DATA B189 rumble volume " + string.Join(", ", Engine.Vortexes.Select(v => { v.View.Sound.Rumble.getVolume(out var volume); return $"{v.Vortex.Entry.Id}: {volume:F3}"; })));
                    }
                    else if (count == 5)
                    {
                        yield return Shot("bigger-five-supers");
                        Check("B133 five supers: 95th at most 1.5 times five normal ones", high <= 1.5f * slow, $"{high:F2} ms, five normal {slow:F2} ms");
                    }
                    int rounds = ObjectCatch.Over, winds = WindPush.Over;
                    double step = ObjectCatch.StepMs / Math.Max(1, ObjectCatch.Steps);
                    Engine.End();
                    Sky.End();
                    w.Set(w.Calm);
                    yield return Wait(8f);
                    yield return FrameTimes(frames);
                    float after = frames[frames.Count / 2], afterHigh = frames[frames.Count * 95 / 100], cost = with - (before + after) / 2;
                    // The two without a tornado differ, or stutter by themselves: something else has the PC.
                    bool busy2 = Math.Abs(after - before) > 1f || Math.Max(beforeHigh, afterHigh) > 2f * Math.Min(before, after);
                    Info($"DATA B252 {what}: cost {cost:F2} ms; without {before:F2} before, {after:F2} after (95th {beforeHigh:F2}, {afterHigh:F2}); " +
                         $"physics step {step:F3} ms on average, look rounds over 3 ms {rounds}, wind steps over 2 ms {winds}" + (busy2 ? "; BUSY PC, doesn't count" : ""));
                    if (!busy2) Check($"B252 {what} cost at most 3 ms", cost <= 3f, $"{cost:F2} ms");
                    else Info($"DATA B252 {what}: not judged, run it again on a quiet PC");
                    Tuning.Rooms = roomsWere;
                }
                Info($"DATA B133 five against none in another view: {median - none:F2} ms");
                Check("B133 no look round over 3 ms", ObjectCatch.LongestScan < 3f, $"{ObjectCatch.LongestScan:F1} ms");
                Check("B133 never more than 8 bangs together", Bangs.MostAtOnce <= 8, $"{Bangs.MostAtOnce}");
            }
            finally
            {
                QualitySettings.vSyncCount = vsync;
                Application.targetFrameRate = cap;
                _stage = home;
                Unpin();
            }
        }

        // ------------------------------------------------------------------ B167

        // The camera far from a standing one: the wind's level there, and that the roar plays.
        private IEnumerator FarSound()
        {
            var player = Character().GetPlayerPosition();
            _view = Flat(ClearYaw(player, 150f));
            _stage = OnGround(player + _view * 100f);
            foreach (var one in new[] { (Kind: TornadoKind.Normal, Height: 78.0), (Kind: TornadoKind.Super, Height: 440.0) })
            {
                Engine.End();
                yield return Frames(2);
                var plan = Standing(one.Kind, one.Height);
                Engine.Start(plan, plan.PlannedArrival + 5);
                foreach (float distance in new[] { 500f, 1000f })
                {
                    var life = Engine.Vortexes[0].Vortex.Life;
                    double wanted = TornadoSound.Gain(distance, life.Height * life.Slim, life.Wind, one.Kind == TornadoKind.Super);
                    yield return Pin(Lifted(_stage - _view * distance + Vector3.up * 10f), _stage);
                    yield return Wait(3f);
                    float level = TornadoSound.Level;
                    int roar = Engine.Vortexes.Sum(v => Playing(v.View.Sound.Roar));
                    Check($"B167 {one.Height:F0} m is heard at {distance:F0} m", roar == 1 && level >= 0.85 * wanted && level <= 1.15 * wanted,
                          $"level {level:F2}, wanted {wanted:F2}, roar playing {roar}");
                }
            }
            Unpin();
        }

        // ------------------------------------------------------------------ B195

        // In town: they wind up one after another in a tornado's warning, follow both switches live, wind down, and pause.
        private IEnumerator SirensSection()
        {
            yield return Teleport(City);
            Check("B195 the recordings are loaded", OwnSounds.Ready);
            Check("B195 quiet before", !Sirens.Sounding && Sirens.Voices == 0, Sirens.Debug());
            var player = Character().GetPlayerPosition();
            _view = Flat(ClearYaw(player, 150f));
            _stage = OnGround(player + _view * 300f);
            var plan = Standing(TornadoKind.Normal, 78);
            // Other sections have sounded them lately; the pause has its own check at the end.
            Tuning.SirenPause = 0;
            // A warning that outlasts the checks up to Stop all.
            Engine.Start(plan, warning: 60);
            int most = 0, voices = 0, steps = 0, last = 0;
            float loudest = 0f;
            for (float t = 0f; t < 30f; t += Time.deltaTime)
            {
                yield return null;
                if (Sirens.Heard > last) steps++;
                last = Sirens.Heard;
                most = Mathf.Max(most, Sirens.Heard);
                voices = Mathf.Max(voices, Sirens.Voices);
                loudest = Mathf.Max(loudest, Sirens.Level);
            }
            Info("DATA B195 " + Sirens.Debug());
            Check("B195 they wind up one after another", most >= 4 && steps >= 3 && loudest > 0.2f, $"{most} heard in {steps} steps, loudest {loudest:F2}");
            Check("B195 at most 14 voices", voices <= 14, $"{voices}");
            Settings.Sirens.Value = false;
            yield return Wait(2.5f);
            Check("B196 switched off in the world: none heard, the tornado stays", Sirens.Voices == 0 && Engine.Vortexes.Count == 1, Sirens.Debug());
            Settings.Sirens.Value = true;
            yield return Wait(2.5f);
            Check("B196 on again", Sirens.Heard >= 2, Sirens.Debug());
            Configure("sirens", "0");
            yield return Wait(2.5f);
            Check("B197 config disasters sirens 0", Sirens.Voices == 0, Sirens.Debug());
            Configure("sirens", "1");
            yield return Wait(2.5f);
            Check("B197 and 1 again", Sirens.Heard >= 2, Sirens.Debug());
            Engine.StopAll();
            yield return Wait(4f);
            Check("B198 Stop all: running down, not cut off", !Sirens.Sounding && Sirens.Heard >= 1, Sirens.Debug());
            var quiet = new Outcome();
            float stopped = Time.time - 4f;
            yield return Until(() => Sirens.Voices == 0, 50f, quiet);
            Info($"DATA B198 quiet {Time.time - stopped:F0} s after Stop all");
            Check("B198 and quiet within 50 s", quiet.Ok, Sirens.Debug());
            Tuning.SirenPause = 1;
            Engine.Start(Standing(TornadoKind.Normal, 78), warning: 20);
            yield return Wait(8f);
            Check("B219 in the pause: a warning without sirens", !Sirens.Sounding && Sirens.Voices == 0 && Engine.WarningLevel > 0.1,
                  $"level {Engine.WarningLevel:F2}; {Sirens.Debug()}");
            Engine.StopAll();
            yield return Wait(8f);
        }

        // ------------------------------------------------------------------ B199

        // A summoned one with its warning: what rises in it, what moves, and that nothing is taken. Then one stopped in it.
        private IEnumerator WarningSection()
        {
            yield return Teleport(City);
            yield return Wait(5f);
            Sky.Off = false;
            Tuning.Warning = 1;
            Tuning.SirenPause = 0;
            var spot = Character().GetPlayerPosition();
            var view = Flat(ClearYaw(spot, 150f));
            var props = new List<Tracked>();
            var cars = new List<Tracked>();
            yield return NearThings(spot + view * 10f, props, cars);
            yield return Wait(3f);
            var all = props.Concat(cars).ToList();
            foreach (var thing in all) thing.Look();
            uint player = IdOfPlayer(0);
            var start = Hip();
            var seen = new Touched();
            WindPush.Shoved = WindPush.Rocked = WindPush.Swung = 0;
            var weather = Disasters.Storm.Find();
            Check("B199 no storm before it", !weather.IsStorm());
            yield return Pin(spot - view * 9f + Vector3.up * 5f, spot + view * 12f + Vector3.up);
            var plan = DisasterMenu.Summon(Presser, 4242u, TornadoKind.Normal);
            Check("B199 summoned", plan != null, Engine.LastRefusal ?? "");
            if (plan == null) { Unpin(); yield break; }
            var vortex = Engine.Vortexes[0];
            float began = Time.time, next = 0f;
            bool unseen = true, siren = false, taken = false;
            float rainAt = -1f, wind = 0f, litter = 0f;
            float sirenAt = -1f, skyAt = -1f, thunderAt = -1f, gustAt = -1f, lateGust = 0f, cloudAt = -1f, downAt = -1f;
            float sirenOff = -1f, silentAt = -1f;
            int thunders = StormBolts.Thunders, warnShot = 0;
            float[] shotAt = { 2f, 20f, 37f };
            string[] shotName = { "warn-0-start", "warn-1-middle", "warn-2-before" };
            void Times(float t)
            {
                var v = vortex.Vortex;
                double gust = v.Gusts.Level(v.Age);
                if (sirenAt < 0f && Sirens.Heard > 0) sirenAt = t;
                if (sirenOff < 0f && sirenAt >= 0f && !Sirens.Sounding) sirenOff = t;
                if (silentAt < 0f && sirenAt >= 0f && Sirens.Voices == 0) silentAt = t;
                if (skyAt < 0f && Engine.WarningLevel > 0.05) skyAt = t;
                if (rainAt < 0f && weather.IsStorm()) rainAt = t;
                if (thunderAt < 0f && StormBolts.Thunders > thunders) thunderAt = t;
                if (gustAt < 0f && gust > 0.2) gustAt = t;
                if (t >= 24f && t < 41f) lateGust = Mathf.Max(lateGust, (float)gust);
                if (cloudAt < 0f && !v.Waiting) cloudAt = t;
                if (downAt < 0f && v.Age >= 0) downAt = t;
            }
            yield return Watching(40f, () =>
            {
                float t = Time.time - began;
                seen.Look(player, 0, start);
                foreach (var thing in all) thing.Look();
                if (vortex.Vortex.Waiting) unseen &= vortex.View == null || vortex.View.Model == null;
                taken |= ObjectCatch.Entries.Count > 0;
                siren |= Sirens.Heard > 0;
                Times(t);
                if (warnShot < 3 && t >= shotAt[warnShot]) StartCoroutine(Shot(shotName[warnShot++]));
                wind = Mathf.Max(wind, TornadoSound.Level);
                litter = Mathf.Max(litter, WindLitter.Shown);
                if (t < next) return;
                next += 1f;
                Info($"DATA B199 {t:F0} s: level {Engine.WarningLevel:F2}, wind {TornadoSound.Level:F3}, breeze {vortex.Vortex.Life.Breeze:F2}, " +
                     $"storm {Disasters.Storm.State} (raining {weather.IsStorm()}), thunders {StormBolts.Thunders}, {WindPush.Shoved} shoved {WindPush.Rocked} rocked " +
                     $"{WindPush.Swung} swung, litter {WindLitter.Shown}, player {(Hip() - start).magnitude:F1} m; " +
                     string.Join(", ", all.Select(x => $"{x.Name} {x.Moved:F1} m")));
            });
            Unpin();
            Check("B199 the sirens sound", siren, Sirens.Debug());
            Check("B199 nothing of the tornado to see", unseen);
            Check("B199 the rain comes about a third of the way in", rainAt > 10f && rainAt < 17f, $"at {rainAt:F1} s");
            Check("B199 the wind is heard", wind > 0.03f, $"loudest {wind:F3}");
            Check("B199 litter blows", litter > 0f, $"{litter:F0} at most");
            // How far they get is only logged: under half of the short warnings have a gust that beats the ground's grip.
            Check("B199 and gusts take hold of things", WindPush.Shoved + WindPush.Rocked + WindPush.Swung > 0,
                  $"{WindPush.Shoved} shoved, {WindPush.Rocked} rocked, {WindPush.Swung} swung, {props.Max(x => x.Moved):F1} m at most");
            Check("B199 nothing is taken or lifted", !taken && all.All(x => !x.Lifted) && seen.Lifts == 0 && !seen.Knocked, seen.ToString());
            float before = wind;
            yield return Watching(2f, () => Times(Time.time - began));
            Check("B199 it forms with no drop in the wind", !vortex.Vortex.Waiting && vortex.View.Model != null && TornadoSound.Level >= 0.9f * before,
                  $"wind {TornadoSound.Level:F3} after {before:F3}");
            Check("B199 the sirens wind down as it forms", !Sirens.Sounding, Sirens.Debug());
            StartCoroutine(Shot("warn-3-forming"));
            yield return Watching(90f, () => Times(Time.time - began), () => downAt >= 0f);
            Info($"DATA B199 timeline, s after the press: sirens {sirenAt:F1}, sky {skyAt:F1}, rain {rainAt:F1}, thunder {thunderAt:F1}, first gust {gustAt:F1}, " +
                 $"sirens wind down {sirenOff:F1}, silent {silentAt:F1}, first cloud {cloudAt:F1}, touchdown {downAt:F1}; strongest gust from 24 to 41 s {lateGust:F2}; moved " +
                 string.Join(", ", all.Select(x => $"{x.Name} {x.Moved:F1} m")));
            Check("B199 a real gust late in the warning", lateGust >= 0.8f, $"{lateGust:F2}");
            Engine.StopAll();
            yield return Wait(15f);
            Check("B199 cleared", Engine.Vortexes.Count == 0 && !weather.IsStorm(), string.Join("; ", Engine.Debug()));

            plan = DisasterMenu.Summon(Presser, 4243u, TornadoKind.Normal);
            yield return Wait(8f);
            Check("B199 a second warning is on", plan != null && Engine.Vortexes.Count == 1 && Engine.Vortexes[0].Vortex.Waiting);
            Engine.StopAll();
            yield return Wait(8f);
            Check("B199 stopped in the warning: gone, sirens running down", Engine.Vortexes.Count == 0 && !Sirens.Sounding && TornadoSound.Level == 0f,
                  Sirens.Debug());
            yield return Wait(12f);
            Check("B199 and the weather is back", !weather.IsStorm() && Disasters.Storm.State == StormState.None);
            Tuning.Warning = 0;
            Tuning.SirenPause = 1;
        }

        // ------------------------------------------------------------------ B137, B166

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
            foreach (bool night in new[] { false, true })
            {
                Engine.End();
                yield return SetTimeAndWait(night ? NightTime : DayTime);
                w.Set(w.Storm);
                yield return Wait(8f);
                foreach (float distance in new[] { 200f, 600f, 950f })
                {
                    // The fog goes by the player's distance, so the player stands where the picture is taken from.
                    var from = OnGround(_stage - _view * distance);
                    Character().SetPlayerPositionAndRotation(from + Vector3.up * 1.5f, Character().GetPlayerRotation(), true);
                    yield return Wait(3f);
                    foreach (double height in night || distance > 900f ? new[] { 440.0 } : new[] { 360.0, 440.0, 520.0 })
                        yield return Picture($"bigger-{(night ? "night" : "day")}-{height:F0}m-at{distance:F0}", false, height, distance);
                }
            }
            Unpin();
        }

        // A mix: a normal one 110 m off and a super 450 m off behind it, seen from where the player stands.
        private IEnumerator Both()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            var forward = Flat(ClearYaw(spot, 150f));
            var right = Vector3.Cross(Vector3.up, forward);
            yield return SetTimeAndWait(DayTime);
            Engine.End();
            yield return Frames(2);
            _stage = OnGround(spot + forward * 110f - right * 45f);
            var near = Standing(TornadoKind.Normal, 78);
            _stage = OnGround(spot + forward * 450f + right * 90f);
            var far = Standing(TornadoKind.Super, 440, LookSeed + 1);
            Engine.Start(near, near.PlannedArrival + 5);
            Engine.Start(far, far.PlannedArrival + 5);
            Sky.Off = false;
            Sky.Request();
            yield return Pin(Lifted(spot - forward * 20f + Vector3.up * 12f), spot + forward * 300f + Vector3.up * 110f);
            yield return Wait(4f);
            var view = NearView.Views.Values.FirstOrDefault();
            Info($"DATA B175 {Engine.Vortexes.Count} live, nearest {view?.Distance:F0} m, fog end {view?.FogEnd:F0} m, far plane {view?.Far:F0} m");
            Check("B175 both are there and the fog reaches the super", Engine.Vortexes.Count == 2 && view != null && view.FogEnd > 450 && view.Far > 450,
                  $"{Engine.Vortexes.Count}, fog end {view?.FogEnd:F0} m");
            yield return Shot("both-0");
            yield return Wait(4f);
            yield return Shot("both-1");
            Unpin();
        }

        // The last bolt, held in the picture: the real flash is too short to catch.
        private IEnumerator BoltPicture()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            _stage = OnGround(spot + Flat(ClearYaw(spot, 150f)) * 200f);
            foreach (bool night in new[] { false, true })
            {
                Engine.End();
                yield return SetTimeAndWait(night ? NightTime : DayTime);
                var plan = Standing(TornadoKind.Normal, 78);
                Engine.Start(plan, plan.PlannedArrival + 5);
                Sky.Off = false;
                Sky.Request();
                var struck = new Outcome();
                yield return Until(() => StormBolts.Flashing, 60f, struck);
                yield return Until(() => !StormBolts.Flashing, 5f, new Outcome());
                var line = GameObject.Find("disasters bolt")?.GetComponent<LineRenderer>();
                Check("B176 a bolt of ours to picture", struck.Ok && line, $"struck {struck.Ok}");
                if (!struck.Ok || !line) continue;
                // A copy: the mod switches its own line off again on the next step.
                var points = new Vector3[line.positionCount];
                line.GetPositions(points);
                var copy = UnityEngine.Object.Instantiate(line.gameObject);
                copy.name = "DisastersSelfTest bolt";
                foreach (var part in copy.GetComponentsInChildren<LineRenderer>(true)) part.enabled = true;
                var here = Character().GetPlayerPosition();
                yield return Pin(Lifted(here + Vector3.up * 14f), points[points.Length - 1] + Vector3.up * 30f);
                yield return Shot("bolt-" + (night ? "night" : "day"));
                UnityEngine.Object.Destroy(copy);
                Unpin();
            }
        }

        // The end of a normal one and of a super, from where the whole of it shows.
        private IEnumerator Ending()
        {
            var player = Vector3.zero;
            yield return OpenSpot(at => player = at);
            yield return Stand(player);
            _view = Flat(ClearYaw(player, 150f));
            _stage = OnGround(player + _view * 130f);
            yield return SetTimeAndWait(DayTime);
            foreach (var (kind, height, distance) in new[] { (TornadoKind.Normal, 78.0, 150f), (TornadoKind.Super, 440.0, 600f) })
            {
                var from = OnGround(_stage - _view * distance);
                Character().SetPlayerPositionAndRotation(from + Vector3.up * 1.5f, Character().GetPlayerRotation(), true);
                yield return Wait(3f);
                yield return Pin(Lifted(_stage - _view * distance + Vector3.up * 60f), _stage + Vector3.up * (0.5f * (float)height));
                var plan = Standing(kind, height);
                int i = 0;
                foreach (double x in new[] { 0.2, 0.5, 0.65, 0.85 })
                    yield return Frame($"bigger-ending-{height:F0}m-{i++}", Standing(kind, height), plan.Life - plan.Dissipation * (1 - x));
            }
            Unpin();
        }

        // ------------------------------------------------------------------ B138

        // Actions only in the mods menu; every setting on the world's page, under the pause menu's Mods button.
        private IEnumerator TwoMenus()
        {
            ShowUi(true);
            ModMenu.Open(Presser);
            yield return Wait(0.7f);
            bool opened = KitProbe.OpenEntry(Presser, "Disasters");
            yield return Wait(1f);
            Info($"DATA B138 open entry returned {opened}, page '{KitProbe.Title(Presser)}', menu open {ModMenu.IsOpen(Presser)}");
            var rows = KitProbe.Rows(Presser).Where(r => r.Kind != "back").ToList();
            string shown = string.Join(" | ", rows.Select(r => $"{r.Kind}:{r.Label}"));
            yield return Shot("bigger-menu");
            // B241: every entry has an icon that loaded, and no label is cut short beside it.
            var icons = new[] { Icons.Root, Icons.Tornado, Icons.Supertornado, Icons.Flood, Icons.Tsunami, Icons.Goo, Icons.Stop };
            Check("B241 every row has an icon and its whole label", rows.Count > 0 && rows.All(r => r.HasIcon && r.LabelFits),
                string.Join(" | ", rows.Select(r => $"{r.Label}: icon={r.HasIcon} {r.LabelWidth:F0} of {r.LabelRoom:F0}")));
            Check("B241 the icons' pictures load", icons.All(i => i.Sprite != null), string.Join(" | ", icons.Where(i => i.Sprite == null).Select(i => i.Error)));
            KitProbe.Back(Presser);
            yield return Wait(0.3f);
            var entry = KitProbe.Rows(Presser).FirstOrDefault(r => r.Kind == "root" && r.Label == "Disasters");
            Check("B241 the Disasters entry has an icon", entry != null && entry.HasIcon);
            yield return Shot("bigger-menu-root");
            ModMenu.Close(Presser);
            Check("B138 the mods menu has the six actions and nothing else",
                string.Join("|", rows.Select(r => r.Label)) == $"{SummonPages.NormalName}|{SummonPages.SuperName}|{Disasters.Flood.FloodTexts.Button}|{Disasters.Tsunami.TsunamiTexts.Button}|{Disasters.Goo.GooTexts.Button}|Stop all", shown);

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
                "Disasters on in this world", "Tornados", "How often disasters come", "Most tornados at once", "Supertornados",
            };
            Check("B138 the world's page has every setting", wanted.All(n => settings.Contains("Row: " + n)), string.Join(" | ", settings));
            yield return Shot("bigger-settings");
            var cancel = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == "Cancel Button");
            if (cancel != null) cancel.onClick.Invoke();
            else pause.TogglePauseMenu(pc);
            yield return Wait(1f);
        }

        private IEnumerator SuperShelter()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 440, 12, 30f, (at, p) => Open(at), out var meets);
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
            var all = lifted.Values.ToList();
            Engine.StopAll();
            yield return Watch(all, 20f, () => all.All(o => !o.Now || Landed(o, out _)));
            Info($"DATA B135 {all.Count} things were lifted");
            AllLanded("B135", all);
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
