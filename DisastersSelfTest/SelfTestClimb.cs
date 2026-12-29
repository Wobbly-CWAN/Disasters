// Climbing out of the water (Mode = round, part "climbout"; plan-climb-out section 6): ledges of five heights and a sheer wall
// over the game's own sea, calm water and 3 m waves, by jump and by grab, two local players at once. Then a tired swimmer,
// a carried prop, a boat's side and the swimming speed. "DATA climbout" lines carry each try. The rules are B820 to B829.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private sealed class Keys
        {
            internal float Stick, Heading, Pitch;
            internal bool Jump, Grab;
            // Grab with the left hand only.
            internal bool OneHand;
            // Or with the right hand only.
            internal bool RightOnly = false;
        }

        private static readonly Dictionary<int, Keys> ClimbKeys = new Dictionary<int, Keys>();

        private static void ClimbInput(PlayerCharacterInput __instance)
        {
            if (!ClimbKeys.TryGetValue(__instance.GetInstanceID(), out var keys)) return;
            var input = __instance.GetLatestInput();
            input.horizontal = 0;
            input.vertical = keys.Stick;
            input.yRotationAngle = keys.Heading;
            input.xRotationAngle = keys.Pitch;
            input.bJump = keys.Jump;
            input.bLeftArmGrab = keys.Grab && !keys.RightOnly;
            input.bRightArmGrab = keys.Grab && !keys.OneHand;
            input.bGameplayCameraExists = true;
            __instance.EnqueueInput(input);
        }

        private static Keys KeysOf(int local)
        {
            var character = Character(local);
            var movement = character ? character.GetPlayerCharacterMovement() : null;
            if (!movement || !movement.playerInput) return new Keys();
            int id = movement.playerInput.GetInstanceID();
            if (!ClimbKeys.TryGetValue(id, out var keys)) ClimbKeys[id] = keys = new Keys();
            return keys;
        }

        private static ModPlayer PlayerAt(int local)
        {
            uint id = IdOfPlayer(local);
            return Net.LocalPlayers.FirstOrDefault(p => p.NetworkId == id);
        }

        // Centres along x from the open sea, each 10 m wide and deep, tops over the flat level.
        private static readonly float[] ClimbTops = { 0.25f, 0.5f, 0.75f, 1f, 1.5f, 4f };
        private const int Wall = 5;
        private const float Half = 5f;
        private static readonly string[] Moments = { "crest", "falling", "trough", "rising", "level" };

        private sealed class ClimbJob
        {
            internal string Set, By;
            // -1: open water.
            internal int Box, Moment = -1, Side = 1;
            // Filled by the try.
            internal bool Done, Out, Climbed, Started;
            internal float StartIn = -1, OutIn = -1;
            internal string Why = "";
        }

        private readonly List<ClimbJob> _climbDone = new List<ClimbJob>();
        private readonly int[] _climbBusyBox = { -1, -1 };
        private readonly float[] _climbHeld = { -99f, -99f };
        private GameObject _climbProp;

        private static Vector3 ClimbBox(int box) => new Vector3(OpenSea.x - 40f + 16f * box, (float)Sea.Flat, OpenSea.z);

        private IEnumerator ClimbSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("climbout the weathers can be read", w != null);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            var tuning = (Disasters.Weather.Tuning.Waves, Disasters.Weather.Tuning.WaveNow, Disasters.Weather.Tuning.WaveTime,
                          Disasters.Weather.Tuning.WaveCalm, Disasters.Weather.Tuning.WaveRain, Disasters.Weather.Tuning.WaveSwim,
                          Disasters.Weather.Tuning.WaveClimb, Disasters.Weather.Tuning.ClimbReach);
            var swim = ModSea.Swim;
            var boxes = new List<GameObject>();
            PatchGroup keys = null;
            HookLog(null);
            _climbDone.Clear();
            try
            {
                keys = ModPatches.Group(this, "test climbout keys " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                    postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check("climbout the input patch applies", keys.Active, keys.Error);
                Disasters.Weather.Tuning.Waves = 1;
                Disasters.Weather.Tuning.WaveSwim = 1;
                Disasters.Weather.Tuning.WaveClimb = 1;
                Disasters.Weather.Tuning.ClimbReach = 1.25;
                Disasters.Weather.Tuning.WaveTime = 10;
                Disasters.Weather.Tuning.WaveCalm = 0.1;
                Disasters.Weather.Tuning.WaveNow = 0;
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                KeepSea();
                Info("DATA climbout still sea: with the mod's waves off the game's own sea lets nobody swim (RD-climbout: every try there died), so no rows");
                Disasters.Weather.Tuning.WaveCalm = 0.25;
                var up = new Outcome();
                yield return Until(() => Sea.Waves && Math.Abs(Sea.Height - 0.25) < 0.02, 60f, up);
                Check("climbout small waves 0.25 m", up.Ok, $"height {Sea.Height:F2}, waves {Sea.Waves}");
                yield return Teleport(new Vector3(OpenSea.x, (float)Sea.Flat, OpenSea.z - 8f));
                var join = new Outcome();
                yield return JoinLocalPlayer(join);
                Check("climbout a second local player", join.Ok, join.Detail);
                int players = join.Ok ? 2 : 1;
                yield return Wait(5f);
                for (int i = 0; i < ClimbTops.Length; i++)
                {
                    var one = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    one.name = "DisastersSelfTest ledge " + ClimbTops[i];
                    one.layer = LayerMask.NameToLayer("World");
                    float tall = Math.Max(4f, ClimbTops[i] + 3f);
                    one.transform.localScale = new Vector3(2f * Half, tall, 2f * Half);
                    one.transform.position = ClimbBox(i) + Vector3.up * (ClimbTops[i] - tall / 2f);
                    boxes.Add(one);
                }
                Physics.SyncTransforms();

                // Near calm: the least the mod calls waves.
                var jobs = ClimbGrid("calm");
                foreach (int box in new[] { 4, Wall })
                    foreach (var by in new[] { "jump", "grab", "jump", "grab" })
                        jobs.Add(new ClimbJob { Set = "refuse", Box = box, By = by });
                jobs.Add(new ClimbJob { Set = "hang", Box = 1, By = "hang" });
                jobs.Add(new ClimbJob { Set = "hang", Box = 1, By = "hang", Side = -1 });
                yield return ClimbRun("calm", jobs, players);

                // A spent swimmer (no lift) and a tiring one.
                foreach (var (name, lift) in new[] { ("spent", 0.0), ("tiring", 0.5) })
                {
                    ModSea.Swim = _ => lift;
                    jobs = new List<ClimbJob>();
                    foreach (int box in new[] { 1, 3 })
                        foreach (var by in new[] { "jump", "grab" })
                            jobs.Add(new ClimbJob { Set = name, Box = box, By = by });
                    yield return ClimbRun(name, jobs, players);
                    ModSea.Swim = swim;
                }

                // 3 m waves.
                Disasters.Weather.Tuning.WaveRain = 3;
                Disasters.Weather.Tuning.WaveNow = 1;
                up = new Outcome();
                yield return Until(() => Sea.Waves && Math.Abs(Sea.Height - 3) < 0.05, 60f, up);
                Check("climbout waves of 3 m", up.Ok, $"height {Sea.Height:F2}");
                yield return Wait(3f);
                jobs = ClimbGrid("waves");
                jobs.Add(new ClimbJob { Set = "hang", Box = 1, By = "hang", Moment = 4 });
                jobs.Add(new ClimbJob { Set = "hang", Box = 1, By = "hang", Moment = 4, Side = -1 });
                jobs.Add(new ClimbJob { Set = "held", Box = 1, By = "hang", Moment = 4 });
                jobs.Add(new ClimbJob { Set = "held", Box = 1, By = "hang", Moment = 4, Side = -1 });
                yield return ClimbRun("waves", jobs, players);

                yield return DropJoinedPlayers();
                players = 1;
                Disasters.Weather.Tuning.WaveNow = 0;
                yield return Until(() => Math.Abs(Sea.Height - 0.25) < 0.02, 60f);
                yield return Guard("climbout prop", ClimbProp(), 200f);
                yield return Guard("climbout speed", ClimbSpeed(), 100f);
                yield return Guard("climbout boat", ClimbBoat(), 200f);

                ClimbReport();
                var left = new List<int>();
                foreach (var local in Enumerable.Range(0, LocalPcs().Count))
                {
                    var movement = Character(local) ? Character(local).GetPlayerCharacterMovement() : null;
                    if (movement) left.Add(movement.lockMovementHandles.Count);
                }
                Check("CO8 nothing left stopping the stick", left.Count > 0 && left.All(n => n == 0), string.Join(",", left));
                Check("climbout no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                ClimbKeys.Clear();
                keys?.Harmony.UnpatchSelf();
                ModSea.Swim = swim;
                (Disasters.Weather.Tuning.Waves, Disasters.Weather.Tuning.WaveNow, Disasters.Weather.Tuning.WaveTime,
                 Disasters.Weather.Tuning.WaveCalm, Disasters.Weather.Tuning.WaveRain, Disasters.Weather.Tuning.WaveSwim,
                 Disasters.Weather.Tuning.WaveClimb, Disasters.Weather.Tuning.ClimbReach) = tuning;
                foreach (var one in boxes) Object.Destroy(one);
                UnhookLog();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        // Four heights, five moments, by jump and by grab: ten tries a height.
        private static List<ClimbJob> ClimbGrid(string set)
        {
            var jobs = new List<ClimbJob>();
            for (int moment = 0; moment < Moments.Length; moment++)
                for (int box = 0; box < 4; box++)
                    foreach (var by in new[] { "jump", "grab" })
                        jobs.Add(new ClimbJob { Set = set, Box = box, By = by, Moment = set == "waves" ? moment : -1, Side = (moment + (by == "jump" ? 0 : 1)) % 2 == 0 ? 1 : -1 });
            return jobs;
        }

        // Both players take tries from one list, never the same box at once, a physics step at a time.
        private IEnumerator ClimbRun(string name, List<ClimbJob> jobs, int players)
        {
            var workers = new IEnumerator[players];
            float began = Time.time;
            while (jobs.Count > 0 || workers.Any(x => x != null))
            {
                if (Time.time - began > 500f) { Check($"climbout {name} in time", false, $"{jobs.Count} tries left"); break; }
                for (int i = 0; i < players; i++)
                {
                    if (workers[i] == null)
                    {
                        var next = jobs.FirstOrDefault(j => players == 1 || j.Box < 0 || j.Box != _climbBusyBox[1 - i]);
                        if (next == null) continue;
                        jobs.Remove(next);
                        _climbBusyBox[i] = next.Box;
                        workers[i] = ClimbTry(i, next);
                    }
                    if (workers[i].MoveNext()) continue;
                    workers[i] = null;
                    _climbBusyBox[i] = -1;
                }
                yield return new WaitForFixedUpdate();
            }
            _climbBusyBox[0] = _climbBusyBox[1] = -1;
            foreach (var keys in ClimbKeys.Values) { keys.Stick = 0; keys.Jump = keys.Grab = false; }
        }

        // One try. Yields once a physics step.
        private IEnumerator ClimbTry(int local, ClimbJob job)
        {
            var keys = KeysOf(local);
            keys.Stick = 0;
            keys.Jump = keys.Grab = false;
            keys.Pitch = 0;
            // A press is remembered for 2.5 s: let the last one be forgotten.
            while (Time.time - _climbHeld[local] < 2.6f) yield return null;
            for (float t = Time.time; (!Character(local) || Character(local).IsDead()) && Time.time - t < 40f;) yield return null;
            var character = Character(local);
            var ragdoll = character.GetRagdollController();
            if (!ragdoll.IsActiveRagdoll()) ragdoll.Wakeup(true);
            float top = job.Box < 0 ? 0 : (float)Sea.Flat + ClimbTops[job.Box];
            var box = job.Box < 0 ? new Vector3(OpenSea.x, (float)Sea.Flat, OpenSea.z - 25f) : ClimbBox(job.Box);
            keys.Heading = job.Side > 0 ? 0f : 180f;
            float away = job.By == "hang" ? 0.35f : 1f;
            float x = box.x, z = box.z - job.Side * (Half + away);
            double At(double t) => Sea.Surface(x, z, t) - Sea.Level;
            if (job.Moment >= 0)
            {
                double best = double.NegativeInfinity, when = Time.fixedTime + 0.8;
                for (double t = Time.fixedTime + 0.8; t < Time.fixedTime + 11; t += 0.05)
                {
                    double s = At(t), ds = (At(t + 0.1) - At(t - 0.1)) / 0.2;
                    double score = job.Moment == 0 ? s : job.Moment == 1 ? -ds : job.Moment == 2 ? -s : job.Moment == 3 ? ds : -Math.Abs(s);
                    if (score > best) { best = score; when = t; }
                }
                while (Time.fixedTime < when - 0.7) yield return null;
            }
            character.SetPlayerPositionAndRotation(new Vector3(x, (float)Sea.Surface(x, z, Sea.StepTime), z), Quaternion.Euler(0f, keys.Heading, 0f), true);
            IntoWater(character, x, z);
            ragdoll.Wakeup(true);
            for (float t = Time.time; Time.time - t < (ModSea.Swim == null ? 0.7f : 0.05f);) yield return null;

            var player = PlayerAt(local);
            var movement = character.GetPlayerCharacterMovement();
            var hip = character.GetHipRigidbody();
            string held = "";
            if (job.By == "hang")
            {
                keys.Grab = true;
                keys.Pitch = -20f;
                for (float t = Time.time; ragdoll.IsActiveRagdoll() && Time.time - t < 4f;) yield return null;
                if (ragdoll.IsActiveRagdoll())
                {
                    var body = character.GetPlayerBody();
                    var edge = new Vector3(x, top - 0.05f, box.z - job.Side * Half);
                    // Back to the edge first: the body may have drifted anywhere, and a joint over a distance flings it.
                    character.SetPlayerPositionAndRotation(new Vector3(x, (float)Sea.Surface(x, z, Sea.StepTime), z), Quaternion.Euler(0f, keys.Heading, 0f), true);
                    for (float t = Time.time; Time.time - t < 0.2f;) yield return null;
                    var reach = new[] { (body.GetLeftHand(), -0.25f), (body.GetRightHand(), 0.25f) };
                    float off = reach.Max(h => Vector3.Distance(h.Item1.transform.position, edge + Vector3.right * h.Item2 * job.Side));
                    if (off > 0.6f)
                    {
                        Skip($"climbout {job.Set} {job.By}{(job.Set == "held" ? " held" : "")} side {job.Side}", $"a hand {off:F2} m from its place, not forced");
                        ClimbLetGo(local, keys);
                        yield break;
                    }
                    foreach (var (hand, side) in reach)
                    {
                        var at = edge + Vector3.right * side * job.Side;
                        var ledge = HangOn(job.Box);
#if NET6_0_OR_GREATER
                        hand.ForceGrab(ledge, new Il2CppSystem.Nullable<Vector3>(ledge.transform.InverseTransformPoint(at)), true);
#else
                        hand.ForceGrab(ledge, ledge.transform.InverseTransformPoint(at), true);
#endif
                    }
                    held = "forced ";
                    for (float t = Time.time; ragdoll.IsActiveRagdoll() && Time.time - t < 3f;) yield return null;
                }
                held += $"hanging, limp {!ragdoll.IsActiveRagdoll()}, hands {Holding(character)}";
                Info($"DATA climbout hang: {held}, hip {hip.position.y - top:F2} from the top");
                if (job.Set == "held")
                {
                    string row = $"climbout hang held side {job.Side}: the hip never over 15 m/s in 10 s of 3 m waves";
                    if (ragdoll.IsActiveRagdoll()) Skip(row, "never went limp: " + held);
                    else
                    {
                        float fastest = 0f, highest = hip.position.y - top;
                        for (float t = Time.fixedTime; Character(local) && !character.IsDead() && Time.fixedTime - t < 10f;)
                        {
                            yield return null;
                            fastest = Math.Max(fastest, hip.velocity.magnitude);
                            highest = Math.Max(highest, hip.position.y - top);
                        }
                        Check(row, fastest <= 15f, $"{fastest:F1} m/s at most, up to {highest:F1} m over the top, {held}"
                                                   + (fastest > 15f ? ": a mod fault, stop and report" : ""));
                    }
                    ClimbLetGo(local, keys);
                    yield break;
                }
                if (ragdoll.IsActiveRagdoll()) { job.Why = "never went limp: " + held; ClimbDone(job, local, keys); yield break; }
                for (float t = Time.time; Time.time - t < 2.2f;) yield return null;
            }

            double s0 = Sea.Surface(x, z, Sea.StepTime) - Sea.Level;
            double ds0 = (At(Time.fixedTime + 0.1) - At(Time.fixedTime - 0.1)) / 0.2;
            string press = $"wave {s0:+0.00;-0.00} going {ds0:+0.00;-0.00}, hip {(job.Box < 0 ? hip.position.y - (float)Sea.Level : hip.position.y - top):+0.00;-0.00} from the {(job.Box < 0 ? "level" : "top")}, "
                           + $"{(job.Box < 0 ? 0f : Math.Abs(hip.position.z - box.z) - Half):F2} m off, facing {hip.transform.eulerAngles.y:F0}";
            float began = Time.time, since = -1f;
            bool was = false;
            var endings = new List<string>();
            keys.Stick = job.By == "hang" ? 0f : 1f;
            keys.Jump = job.By == "jump" || job.By == "hang";
            if (job.By == "grab") keys.Grab = true;
            while (Time.time - began < 3f || since >= 0)
            {
                yield return null;
                if (!character || character.IsDead()) { endings.Add("died"); break; }
                bool busy = ClimbOut.Busy(player);
                if (busy && !was)
                {
                    job.Started = true;
                    if (job.StartIn < 0) job.StartIn = Time.time - began;
                    if (job.By == "hang") keys.Grab = false;
                }
                if (!busy && was)
                {
                    var how = ClimbOut.Last;
                    endings.Add(how);
                    if (how == "out") { job.Climbed = true; keys.Jump = keys.Grab = false; }
                }
                was = busy;
                if (keys.Jump || keys.Grab) _climbHeld[local] = Time.time;
                if (job.Box < 0) continue;
                var p = hip.position;
                bool on = !busy && Math.Abs(p.x - box.x) <= Half + 0.1f && Math.Abs(p.z - box.z) <= Half + 0.1f && Math.Abs(Feet(character) - top) <= 0.3f;
                if (on)
                {
                    keys.Stick = 0;
                    keys.Jump = keys.Grab = false;
                    if (since < 0) since = Time.time;
                    if (Time.time - since >= 0.3f) { job.Out = since - began <= 3f; job.OutIn = since - began; break; }
                }
                else
                {
                    since = -1f;
                    if (Time.time - began < 3f && job.By != "hang") keys.Stick = 1f;
                }
            }
            var end = hip.position;
            job.Why = press + "; " + (endings.Count > 0 ? "climbs ended: " + string.Join(", ", endings) : job.Started ? "a climb still going" : "no climb started");
            if (!job.Out && job.Box >= 0)
                job.Why += $"; at the end hip {end.y - top:+0.00;-0.00} from the top, {Math.Abs(end.z - box.z) - Half:F2} m off the face (x {end.x - box.x:F2}), "
                           + $"active {ragdoll.IsActiveRagdoll()}, knocked {ragdoll.IsKnockedout()}, can jump {movement.CanJump()}, {SeaPeople.DownLine(player)}";
            ClimbDone(job, local, keys);
        }

        private static GameObject HangOn(int box) => GameObject.Find("DisastersSelfTest ledge " + ClimbTops[box]);

        // The lowest point of the body.
        private static float Feet(PlayerCharacter character) =>
            character.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger && c.attachedRigidbody)
                .Select(c => c.bounds.min.y).DefaultIfEmpty(float.MaxValue).Min();

        private static string Holding(PlayerCharacter character)
        {
            var body = character.GetPlayerBody();
            var left = body.GetLeftHand().GetGrabbingObject();
            var right = body.GetRightHand().GetGrabbingObject();
            return $"{(left ? left.name : "-")}/{(right ? right.name : "-")}";
        }

        private void ClimbLetGo(int local, Keys keys)
        {
            if (keys.Jump || keys.Grab) _climbHeld[local] = Time.time;
            keys.Stick = 0;
            keys.Jump = keys.Grab = false;
            keys.Pitch = 0;
        }

        private void ClimbDone(ClimbJob job, int local, Keys keys)
        {
            ClimbLetGo(local, keys);
            job.Done = true;
            _climbDone.Add(job);
            string top = job.Box < 0 ? "open" : ClimbTops[job.Box].ToString("0.00");
            Info($"DATA climbout TRY {job.Set} {top} {job.By}{(job.Moment < 0 ? "" : " " + Moments[job.Moment])} p{local} side {job.Side}: "
                 + $"{(job.Out ? $"OUT in {job.OutIn:F2} s{(job.Climbed ? "" : " (no climb)")}" : "not out")}, start {job.StartIn:F2} s. {job.Why}");
        }

        private void ClimbReport()
        {
            foreach (var group in _climbDone.Where(j => j.Box >= 0).GroupBy(j => (j.Set, j.Box)))
            {
                int outs = group.Count(j => j.Out), n = group.Count();
                string line = $"{outs} of {n} out ({group.Count(j => j.Out && !j.Climbed)} with no climb), jump {group.Count(j => j.By == "jump" && j.Out)}/{group.Count(j => j.By == "jump")}, "
                              + $"grab {group.Count(j => j.By == "grab" && j.Out)}/{group.Count(j => j.By == "grab")}, "
                              + $"slowest {(outs > 0 ? group.Where(j => j.Out).Max(j => j.OutIn) : 0):F2} s";
                string what = $"climbout {group.Key.Set} {ClimbTops[group.Key.Box]:0.00} m";
                if (group.Key.Set == "refuse") Check(what + ": refused", outs == 0 && !group.Any(j => j.Started), line);
                else if (group.Key.Set == "calm" || group.Key.Set == "waves") Check(what + ": out within 3 s in 9 of 10", n == 10 && outs >= 9, line);
                else Check(what + ": out", outs == n, line);
            }
        }

        // With no flood on the game deletes a loose thing after 6 s in deep water.
        private IEnumerator ClimbBarrel()
        {
            var made = new List<Tracked>();
            yield return Spawn(Barrel, new Vector3(OpenSea.x, (float)Sea.Level + 0.5f, OpenSea.z - 20f), made, "a floating prop", asSceneObject: false);
            _climbProp = made.Count > 0 ? made[0].Original : null;
            var loose = _climbProp ? _climbProp.GetComponentInChildren<DynamicObject>() : null;
            if (loose) loose.SetOverrideDestroyInWater(true);
        }

        private IEnumerator ClimbProp()
        {
            yield return ClimbBarrel();
            if (!_climbProp) yield break;
            var keys = KeysOf(0);
            int done = 0, falseStarts = 0, offered = 0, kept = 0, outs = 0, tries = 0;
            foreach (int box in new[] { -1, -1, -1, 1, 1, 1 })
            {
                var character = Character();
                var player = PlayerAt(0);
                var at = box < 0 ? new Vector3(OpenSea.x, (float)Sea.Flat, OpenSea.z - 25f) : ClimbBox(box) + new Vector3(0, 0, -Half - 1f);
                keys.Stick = 0;
                keys.Jump = false;
                keys.Heading = 0;
                for (float t = Time.time; Time.time - t < 2.7f;) yield return new WaitForFixedUpdate();
                character.SetPlayerPositionAndRotation(at, Quaternion.identity, true);
                IntoWater(character, at.x, at.z);
                character.GetRagdollController().Wakeup(true);
                keys.Grab = true;
                if (!_climbProp) yield return ClimbBarrel();
                var body = _climbProp ? _climbProp.GetComponentInChildren<Rigidbody>() : null;
                if (!body) { Check("climbout prop: still there", false); yield break; }
                body.position = body.transform.position = at + new Vector3(0, 0.2f, 0.7f);
                body.velocity = Vector3.zero;
                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();
                var hands = character.GetPlayerBody();
                hands.GetLeftHand().ForceGrab(body.gameObject, default, true);
                hands.GetRightHand().ForceGrab(body.gameObject, default, true);
                for (float t = Time.time; Time.time - t < 0.7f;) yield return new WaitForFixedUpdate();
                bool holds = hands.GetLeftHand().GetGrabbingObject() || hands.GetRightHand().GetGrabbingObject();
                if (!holds) { Info($"DATA climbout prop try {box}: not held"); continue; }
                done++;
                int before = ClimbOut.Started;
                bool saw = false, on = false;
                keys.Stick = 1;
                keys.Jump = true;
                float began = Time.time;
                var how = new List<string>();
                bool was = false;
                float highest = 0;
                while (Time.time - began < 3f)
                {
                    yield return new WaitForFixedUpdate();
                    saw |= ClimbOut.Of(player) != null;
                    highest = Math.Max(highest, character.GetHipRigidbody().position.y - (float)Sea.Level);
                    bool busy = ClimbOut.Busy(player);
                    if (was && !busy) { how.Add(ClimbOut.Last); if (ClimbOut.Last == "out") { keys.Jump = false; keys.Stick = 0; on = true; } }
                    was = busy;
                }
                keys.Jump = false;
                keys.Stick = 0;
                bool still = hands.GetLeftHand().GetGrabbingObject() || hands.GetRightHand().GetGrabbingObject();
                var hip = character.GetHipRigidbody().position;
                if (box < 0)
                {
                    if (ClimbOut.Started > before || highest > 3f) falseStarts++;
                    if (saw) offered++;
                }
                else
                {
                    tries++;
                    if (on && hip.y - 0.55f >= (float)Sea.Flat + ClimbTops[box] - 0.1f) outs++;
                    if (still) kept++;
                }
                Info($"DATA climbout prop try {(box < 0 ? "open" : "at 0.5")}: climbs {ClimbOut.Started - before} ({string.Join(", ", how)}), offer {saw}, still held {still}, hip {hip.y - (float)Sea.Level:F2} from the level, highest {highest:F2}");
                keys.Grab = false;
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
            }
            keys.Grab = false;
            Check("climbout a carried prop is no ledge (open water, jump and stick)", done - tries == 3 && falseStarts == 0 && offered == 0,
                  $"{done - tries} held tries, {falseStarts} climbs started, offered in {offered}");
            Check("climbout with a prop in hand, out at 0.5 m and still holding", tries == 3 && outs == 3 && kept == 3, $"{outs} of {tries} out, {kept} still holding");
            var behaviour = _climbProp ? _climbProp.GetComponent<HawkNetworking.HawkNetworkBehaviour>() : null;
            if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
        }

        // Open water, the stick forward for 5 s, with the jump held and without.
        private IEnumerator ClimbSpeed()
        {
            var keys = KeysOf(0);
            var far = new float[2];
            int climbs = 0;
            for (int k = 0; k < 4; k++)
            {
                bool jump = k == 1 || k == 2;
                var character = Character();
                var at = new Vector3(OpenSea.x, (float)Sea.Flat, OpenSea.z - 40f);
                keys.Stick = 0;
                keys.Jump = keys.Grab = false;
                keys.Heading = 0;
                for (float t = Time.time; Time.time - t < 2.7f;) yield return new WaitForFixedUpdate();
                character.SetPlayerPositionAndRotation(at, Quaternion.identity, true);
                IntoWater(character, at.x, at.z);
                character.GetRagdollController().Wakeup(true);
                keys.Stick = 1;
                for (float t = Time.time; Time.time - t < 1f;) yield return new WaitForFixedUpdate();
                var from = character.GetHipRigidbody().position;
                int before = ClimbOut.Started;
                keys.Jump = jump;
                for (float t = Time.time; Time.time - t < 5f;) yield return new WaitForFixedUpdate();
                var moved = character.GetHipRigidbody().position - from;
                climbs += ClimbOut.Started - before;
                moved.y = 0;
                far[jump ? 1 : 0] += moved.magnitude / 2f;
                keys.Stick = 0;
                keys.Jump = false;
                Info($"DATA climbout speed jump {jump}: {moved.magnitude:F2} m in 5 s");
            }
            float off = Math.Abs(far[1] - far[0]) / Math.Max(0.01f, far[0]);
            Check("CO7 swimming speed the same with jump held (5 %)", far[0] > 2f && off <= 0.05f && climbs == 0,
                  $"{far[0] / 5:F2} m/s without, {far[1] / 5:F2} with, {off * 100:F1} % apart, {climbs} climbs");
        }

        // A boat's side: "Climb aboard" as before, and the jump at the hull.
        private IEnumerator ClimbBoat()
        {
            yield return Launch("motorboat", MotorBoat, 0f, -35f, 90f);
            if (_fleet.Count == 0) { Check("climbout a boat", false, "none spawned"); yield break; }
            var boat = _fleet[0];
            yield return Wait(4f);
            var keys = KeysOf(0);
            int aboard = 0, jumped = 0;
            for (int k = 0; k < 4; k++)
            {
                bool jump = k >= 2;
                Refind(boat);
                if (!boat.Vehicle) break;
                var character = Character();
                var player = PlayerAt(0);
                keys.Stick = 0;
                keys.Jump = keys.Grab = false;
                for (float t = Time.time; Time.time - t < 2.7f;) yield return new WaitForFixedUpdate();
                var hull = boat.Vehicle.transform.position;
                var beside = hull + boat.Vehicle.transform.right * (k % 2 == 0 ? 2.5f : -2.5f);
                character.SetPlayerPositionAndRotation(beside, Quaternion.identity, true);
                IntoWater(character, beside.x, beside.z);
                character.GetRagdollController().Wakeup(true);
                var to = hull - beside;
                keys.Heading = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                for (float t = Time.time; Time.time - t < 0.7f;) yield return new WaitForFixedUpdate();
                int before = ClimbOut.Started;
                float began = Time.time;
                bool shown = false, targeted = false;
                keys.Stick = 1;
                keys.Jump = jump;
                while (Time.time - began < (jump ? 3f : 8f))
                {
                    yield return new WaitForFixedUpdate();
                    var button = SeaClimb.Of(player);
                    shown |= button != null;
                    var near = boat.Vehicle.transform.position - character.GetHipRigidbody().position;
                    keys.Heading = Mathf.Atan2(near.x, near.z) * Mathf.Rad2Deg;
                    if (ClimbOut.Started > before && !ClimbOut.Busy(player)) { keys.Stick = 0; keys.Jump = false; break; }
                    if (!jump && button != null && button.IsTargetedBy(player)) { targeted = true; break; }
                }
                keys.Stick = 0;
                keys.Jump = false;
                if (!jump)
                {
                    bool pressed = targeted && Edition.PressInteract(LocalPc(0).GetPlayerControllerInteractor());
                    var seated = new Outcome();
                    yield return Until(() => player.IsSeated == true, 3f, seated);
                    if (seated.Ok) aboard++;
                    Info($"DATA climbout boat aboard try: shown {shown}, targeted {targeted}, pressed {pressed}, seated {seated.Ok}, climbs out {ClimbOut.Started - before}");
                    if (seated.Ok)
                    {
                        var interactor = LocalPc(0).GetPlayerControllerInteractor();
                        var seat = ModInterop.As<ActionEnterExitInteract>(interactor.GetEnteredAction());
                        if (seat != null) seat.RequestExit(LocalPc(0));
                        yield return Wait(2f);
                    }
                }
                else
                {
                    yield return Wait(1f);
                    var p = character.GetHipRigidbody().position;
                    bool deck = !SeaPeople.Floats(player) && p.y > (float)Sea.Level + 0.2f;
                    if (deck) jumped++;
                    Info($"DATA climbout boat jump try: climbs {ClimbOut.Started - before}, last {ClimbOut.Last}, out of the water {deck}, hip {p.y - (float)Sea.Level:F2} from the level, {Vector3.Distance(p, boat.Vehicle.transform.position):F1} m from the boat, shown {shown}");
                }
            }
            Check("CO6 the boat: Climb aboard seats as before", aboard == 2, $"{aboard} of 2");
            Info($"DATA climbout boat: out of the water by jump {jumped} of 2");
            var behaviour = boat.Vehicle ? boat.Vehicle.GetComponent<HawkNetworking.HawkNetworkBehaviour>() : null;
            if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
            _fleet.Clear();
        }
    }
}
