// The short compatibility run (Mode = compat), the same on every game version, about 6 minutes: the menu and the world's
// page, a summoned one with a short warning and buildup (K2), a player and a car lifted and set down (K3), a summoned
// super (K4), a room (K5), Stop all (K6), a short flood with the storm sea (K8), a short tsunami (K9, about 6 minutes more)
// the meltdown (K10, SelfTestGooShort.cs, about 4 minutes) and the save before and after (K7). It uses only what old builds
// have too.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Sky = Disasters.Storm;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private float _compatStart;

        private void Step(string name) => Info($"DATA K step {name} at {Time.realtimeSinceStartup - _compatStart:F0} s");

        private IEnumerator Compat()
        {
            _compatStart = Time.realtimeSinceStartup;
            yield return Wait(3f);
            Info($"DATA K0 game {GameInfo.Version} ({GameInfo.Flavour})");
            yield return Ready();
            HookLog(null);
            Step("K1 menu");
            yield return Guard("K1 menu and world page", TwoMenus(), 60f);
            var copies = new Dictionary<string, string>();
            Step("K7 save before");
            yield return Guard("K7 save before", SaveBefore(copies), 90f);
            Step("K2 summon");
            yield return Guard("K2 a summoned one", CompatSummon(), 150f);
            yield return Guard("K2 done", BigDone(), 60f);
            Step("K3 lift");
            yield return Guard("K3 a player and a car", CompatLift(), 130f);
            yield return Guard("K3 done", BigDone(), 60f);
            Step("K4 super");
            yield return Guard("K4 a super", CompatSuper(), 100f);
            yield return Guard("K4 done", BigDone(), 60f);
            Step("K5 room");
            yield return Guard("K5 a room", CompatRoom(), 100f);
            yield return Guard("K5 done", BigDone(), 60f);
            Step("K8 flood");
            yield return Guard("K8 a short flood", ShortFlood("K8", false), 360f);
            Step("K9 tsunami");
            yield return Guard("K9 a short tsunami", ShortTsunami("K9"), 700f);
            Step("K10 meltdown");
            yield return Guard("K10 the meltdown", ShortMeltdown("K10"), 300f);
            Step("K7 save after");
            yield return Guard("K7 save after", SaveAfter(copies), 90f);
            UnhookLog();
            Check("K no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            Step("end");
        }

        private IEnumerator SaveBefore(Dictionary<string, string> copies)
        {
            yield return Teleport(City);
            yield return Snapshot("compat a", copies);
            yield return Wait(10f);
            yield return Snapshot("compat b", copies);
        }

        private IEnumerator SaveAfter(Dictionary<string, string> copies, ICollection<string> handOut = null)
        {
            CleanSpawned();
            yield return Teleport(City);
            yield return Snapshot("compat c", copies);
            if (copies.Count < 3 || copies.Values.Any(v => v == null)) { Check("K7 three copies of the save", false); yield break; }
            var control = SaveDiff.Folders(copies["compat a"], copies["compat b"]);
            var changed = SaveDiff.Folders(copies["compat b"], copies["compat c"]);
            foreach (var one in control) Info($"DATA K7 control {one.Key} {one.Value}");
            foreach (var one in changed) Info($"DATA K7 after {one.Key} {one.Value}");
            if (handOut != null) DropHandOut(changed, handOut);
            // A flood ran before (K8, or the waves of Mode = next): the weather it leaves is ordinary.
            var bad = SaveDiff.Unexplained(changed, control, true);
            foreach (var one in bad) Info($"DATA K7 UNEXPLAINED {one}");
            Check("K7 the save is unchanged apart from normal play", bad.Count == 0,
                  bad.Count == 0 ? $"{changed.Count} changes, all ordinary" : string.Join("; ", bad.Take(8)));
        }

        // The clothes a joined player was handed ("Unlocked clothing <name> type <Hat|Top|Bottom>") can reach the file only
        // with a later save. Per type, as many new wardrobe places as there were lines are theirs; any other change stays.
        private void DropHandOut(SortedDictionary<string, string> changed, ICollection<string> lines)
        {
            foreach (var type in new[] { "Hat", "Top", "Bottom" })
            {
                int handed = lines.Count(l => l.TrimEnd().EndsWith(" type " + type));
                string list = $":WardrobeData.Wardrobe{type}s[";
                foreach (var count in changed.Keys.Where(k => k.EndsWith(list + "count]")).ToList())
                {
                    var was = changed[count].Split(new[] { " -> " }, System.StringSplitOptions.None);
                    if (was.Length != 2 || !int.TryParse(was[0], out var from) || !int.TryParse(was[1], out var to)
                        || to <= from || to - from > handed) continue;
                    var head = count.Substring(0, count.Length - "count]".Length);
                    for (int i = from; i < to; i++)
                        foreach (var key in changed.Keys.Where(k => k.StartsWith($"{head}{i}].") && changed[k].StartsWith("(none) -> ")).ToList())
                            changed.Remove(key);
                    changed.Remove(count);
                    Info($"DATA K7 baseline hand-out: {to - from} new {type} places, {handed} lines");
                }
            }
        }

        // The real summon with a 10 s warning: what is seen and heard from the press until it stands, then Stop all.
        private IEnumerator CompatSummon()
        {
            yield return Teleport(City);
            var weather = Sky.Find();
            Check("K2 a weather system", weather);
            if (!weather) yield break;
            Sky.Off = false;
            Tuning.Warning = 0.25;
            Tuning.Buildup = 0.2;
            Tuning.Distance = 0.5;
            Tuning.SirenPause = 0;
            try
            {
                Check("K2 the recordings are loaded", OwnSounds.Ready);
                bool stormBefore = weather.IsStorm();
                var plan = DisasterMenu.Summon(Presser, 4242u, TornadoKind.Normal);
                Check("K2 summoned", plan != null, Engine.LastRefusal ?? "");
                if (plan == null || Engine.Vortexes.Count == 0) yield break;
                var live = Engine.Vortexes[0];
                int sirens = 0, dust = 0, litter = 0;
                bool storm = false, rumble = false, gusts = false, roar = false;
                float wind = 0f, formedAt = -1f, began = Time.time;
                yield return Watching(60f, () =>
                {
                    sirens = Mathf.Max(sirens, Sirens.Heard);
                    storm |= weather.IsStorm();
                    dust = Mathf.Max(dust, GroundDust.Shown);
                    litter = Mathf.Max(litter, WindLitter.Shown);
                    wind = Mathf.Max(wind, TornadoSound.Level);
                    var sound = live.View?.Sound;
                    if (sound != null)
                    {
                        rumble |= OwnSounds.Playing(sound.Rumble);
                        gusts |= Playing(sound.Gusts) == 1;
                        roar |= Playing(sound.Roar) == 1;
                    }
                    if (formedAt < 0f && live.Vortex.Age >= 0 && live.View?.Model != null) formedAt = Time.time - began;
                }, () => formedAt >= 0f && Time.time - began > formedAt + 3f);
                Check("K2 it forms", formedAt >= 0f, $"touchdown after {formedAt:F0} s");
                if (formedAt >= 0f)
                {
                    var foot = live.Vortex.Foot;
                    var ground = new Vector3((float)foot.x, (float)foot.y, (float)foot.z);
                    var from = Character().GetPlayerPosition() - ground;
                    from.y = 0f;
                    var dir = from.normalized;
                    ShowUi(false);
                    yield return Pin(Lifted(ground + dir * 110f + Vector3.up * 25f), ground + Vector3.up * 35f);
                    yield return Wait(1f);
                    dust = Mathf.Max(dust, GroundDust.Shown);
                    var funnel = live.View?.Model != null
                        ? live.View.Model.Root.GetComponentsInChildren<Renderer>().Count(r => r.enabled && r.isVisible) : 0;
                    Check("K2 the funnel is drawn", funnel > 0, $"{funnel} renderers in view");
                    yield return Shot("compat-funnel");
                    yield return Pin(Lifted(ground + dir * 40f + Vector3.up * 8f), ground);
                    yield return Wait(1f);
                    dust = Mathf.Max(dust, GroundDust.Shown);
                    yield return Shot("compat-dust");
                    Unpin();
                    ShowUi(true);
                }
                Check("K2 sirens", sirens > 0, $"{sirens} heard");
                Check("K2 the storm comes", storm && !stormBefore, $"before {stormBefore}, during {storm}");
                Check("K2 ground dust", dust > 0, $"{dust} puffs");
                Check("K2 litter", litter > 0, $"{litter} bits");
                Check("K2 the wind sounds", wind > 0.03f && (gusts || roar), $"level {wind:F3}, gusts {gusts}, roar {roar}");
                Check("K2 the rumble plays", rumble);
                Step("K6 stop all");
                yield return PressButton("Stop all");
                yield return Cleared("K6", weather);
            }
            finally
            {
                Tuning.Warning = 0;
                Tuning.Buildup = 1;
                Tuning.Distance = 1;
                Tuning.SirenPause = 1;
            }
        }

        // Stop all leaves nothing behind.
        private IEnumerator Cleared(string id, WeatherSystem weather)
        {
            var gone = new Outcome();
            yield return Until(() => Engine.Vortexes.Count == 0, 20f, gone);
            Check($"{id} the tornado is gone", gone.Ok, string.Join("; ", Engine.Debug()));
            var calm = new Outcome();
            yield return Until(() => !weather.IsStorm() && Sky.State == StormState.None, 45f, calm);
            Check($"{id} the weather is back", calm.Ok, $"storm {weather.IsStorm()}, {Sky.State}");
            yield return Wait(4f);
            Check($"{id} nothing is left behind", ObjectCatch.Entries.Count == 0 && !Holders() && !Sirens.Sounding && TornadoSound.Level == 0f
                  && GroundDust.Shown == 0 && WindLitter.Shown == 0,
                  $"held {ObjectCatch.Entries.Count}, holders {Holders()}, sirens {Sirens.Sounding}, wind {TornadoSound.Level:F2}, dust {GroundDust.Shown}, litter {WindLitter.Shown}");
        }

        // One aimed over the player and a parked car beside them.
        private IEnumerator CompatLift()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 78, 12, 30f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            var address = VehicleAddress(PlainCar);
            Check("K3 a car to copy", address != null);
            var cars = new List<Tracked>();
            if (address != null) yield return Spawn(address, OnGround(meets + Vector3.right * 7f, 1f), cars, "compat car");
            yield return Settle(cars);
            uint id = IdOfPlayer(0);
            var from = Hip();
            var seen = new Touched();
            bool shot = false;
            ShowUi(false);
            // What the toolkit is told about the take and the give-back.
            int opened = 0, closed = 0, ofCar = 0, ofPlayer = 0;
            var carBodies = new HashSet<Rigidbody>();
            Action<ModClaimEvent> onClaim = e =>
            {
                if (!ReferenceEquals(e.Mod, Plugin.Instance)) return;
                opened++;
                if (e.Player != null) ofPlayer++;
                else if (e.Body && e.Body.GetComponent<PlayerVehicle>()) { ofCar++; carBodies.Add(e.Body); }
            };
            Action<ModClaimEvent> onRelease = e => { if (ReferenceEquals(e.Mod, Plugin.Instance)) closed++; };
            ModPhysics.Claimed += onClaim;
            ModPhysics.Released += onRelease;
            Engine.Start(plan, _lead);
            yield return Watching(55f, () =>
            {
                seen.Look(id, 0, from);
                foreach (var car in cars) car.Look();
                if (!shot && seen.Lifts > 0 && Hip().y - from.y > 6f) { shot = true; StartCoroutine(Shot("compat-lifted")); }
            }, () => seen.Throws > 0 && Caught(id) != null && Caught(id).FallUntil == 0 && cars.All(c => c.Lifted && !c.Held));
            Info($"DATA K3 player {seen}; car " + string.Join(", ", cars.Select(c => $"lifted {c.Lifted}, up {c.Up:F1} m, moved {c.Moved:F1} m")));
            Check("K3 the player is lifted and thrown", seen.Lifts > 0 && seen.Throws > 0, seen.ToString());
            Check("K3 the car is lifted", cars.Count == 1 && cars[0].Lifted && cars[0].Up > 2f,
                  cars.Count == 1 ? $"lifted {cars[0].Lifted}, up {cars[0].Up:F1} m" : "no car");
            Engine.StopAll();
            yield return Watch(cars, 20f, () => cars.All(c => !c.Now || Landed(c, out _)));
            yield return StandsUp("K3");
            AllLanded("K3 the car", cars);
            ModPhysics.Claimed -= onClaim;
            ModPhysics.Released -= onRelease;
            Check("K3 a claim opens for the car and the player", ofCar > 0 && ofPlayer > 0, $"{opened} opened, {ofCar} vehicle, {ofPlayer} player");
            int still = carBodies.Count(b => b && ModPhysics.IsClaimed(b, out var by, out _) && ReferenceEquals(by, Plugin.Instance));
            Check("K3 every claim closes and the car is given back", opened > 0 && closed == opened && still == 0 && Claims.Count == 0 && Claims.Forgotten == 0,
                  $"{opened} opened, {closed} closed, still claimed {still}, open {Claims.Count}, closed by the net {Claims.Forgotten}");
            ShowUi(true);
        }

        // The real summon of a super, without a warning.
        private IEnumerator CompatSuper()
        {
            yield return Teleport(City);
            var weather = Sky.Find();
            Sky.Off = false;
            Tuning.Buildup = 0.2;
            Tuning.Distance = 0.7;
            try
            {
                var plan = DisasterMenu.Summon(Presser, 4243u, TornadoKind.Super);
                Check("K4 a super is summoned", plan != null, Engine.LastRefusal ?? "");
                if (plan == null || Engine.Vortexes.Count == 0) yield break;
                var live = Engine.Vortexes[0];
                var formed = new Outcome();
                yield return Until(() => live.Vortex.Age >= 2 && live.View?.Model != null, 45f, formed);
                Check("K4 it forms", formed.Ok, $"{plan.Height:F0} m");
                if (formed.Ok)
                {
                    var foot = live.Vortex.Foot;
                    var ground = new Vector3((float)foot.x, (float)foot.y, (float)foot.z);
                    var from = Character().GetPlayerPosition() - ground;
                    from.y = 0f;
                    ShowUi(false);
                    yield return Pin(Lifted(ground + from.normalized * 550f + Vector3.up * 90f), ground + Vector3.up * 160f);
                    yield return Wait(1f);
                    var funnel = live.View.Model.Root.GetComponentsInChildren<Renderer>().Count(r => r.enabled && r.isVisible);
                    Check("K4 and is drawn", funnel > 0 && plan.Height >= 300, $"{funnel} renderers in view, {plan.Height:F0} m");
                    yield return Shot("compat-super");
                    Unpin();
                    ShowUi(true);
                }
                yield return PressButton("Stop all");
                if (weather) yield return Cleared("K4 after Stop all,", weather);
            }
            finally
            {
                Tuning.Buildup = 1;
                Tuning.Distance = 1;
            }
        }

        private IEnumerator CompatRoom()
        {
            double lift = Tuning.Lift, strength = Tuning.Strength, wind = Tuning.Wind;
            Tuning.Lift = 0.01;
            Tuning.Strength = 0;
            Tuning.Wind = 0;
            Tuning.Rooms = 1;
            try
            {
                var looks = new Outcome();
                yield return Until(() => LookAssets.Done, 30f, looks);
                Sky.Off = true;
                yield return InRoom("R1-mall", ShelterPlaces[1]);
            }
            finally
            {
                Tuning.Lift = lift;
                Tuning.Strength = strength;
                Tuning.Wind = wind;
                Rooms.NoShrink = false;
                Unpin();
                ShowUi(true);
                Engine.End();
            }
        }
    }
}
