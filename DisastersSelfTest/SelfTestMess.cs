// How a flood's leftovers look and go (Mode = round, part "mess", about 4 minutes): M1 to M9. The rules are B667 to B682 in
// DisastersTests; here is what needs the game. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using ModdingToolkit;
using UnityEngine;
using Wet = Disasters.Water;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private Action _messBack;
        private readonly List<string> _messErrors = new List<string>();

        private void RestoreMess()
        {
            var back = _messBack;
            _messBack = null;
            back?.Invoke();
        }

        // A flood that ended by itself leaves what somebody looked at or stood by: cleaned up quickly, with nobody looking.
        private IEnumerator Tidy(string id)
        {
            if (Wet.Guard.DueCount == 0) yield break;
            double was = Disasters.Tuning.Clean;
            Disasters.Tuning.Clean = 20;
            var up = Character().GetPlayerPosition() + Vector3.up * 40f;
            yield return Pin(up, up + new Vector3(0.1f, 10f, 0f));
            var done = new Outcome();
            yield return Until(() => Wet.Guard.DueCount == 0, 60f, done);
            Unpin();
            Disasters.Tuning.Clean = was;
            Info($"DATA {id} cleaned up after {done.Seconds:F1} s, {Wet.Guard.DueCount} still due");
        }

        private static bool MessInView(Vector3 at)
        {
            foreach (var view in ModCameras.All)
            {
                if (!view.IsValid || !view.Camera) continue;
                var p = view.Camera.WorldToViewportPoint(at);
                if (p.z > 0f && p.x > 0.05f && p.x < 0.95f && p.y > 0.05f && p.y < 0.95f
                    && !Physics.Linecast(view.Camera.transform.position, at + Vector3.up * 0.3f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        private static string MessLeft() =>
            $"{Wet.Dirt.Count} stains, {Wet.Bits.Count} bits, {Wet.Debris.Count} debris, {Wet.WetTraffic.Wrecks} wrecks, {Wet.Guard.DueCount} due";

        // Nothing solid at it or over it: never inside a building.
        private static bool MessOpen(Vector3 at) =>
            !Physics.CheckSphere(at, 0.3f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
            && (!Physics.Raycast(new Vector3(at.x, 600f, at.z), Vector3.down, out var hit, 700f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                || hit.point.y < at.y - 0.3f);

        private static bool MessSees(Vector3 eye, Vector3 at) =>
            !Physics.Linecast(eye, at + Vector3.up * 0.15f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);

        // An eye under open sky with a clear view of a place and what is round it, at one of these distances and heights.
        private static bool MessClear(Vector3 at, out Vector3 eye, params (float Far, float Up)[] from)
        {
            for (int most = 4; most >= 2; most--)
                foreach (var (far, up) in from)
                    for (int turn = 0; turn < 16; turn++)
                    {
                        eye = at + Quaternion.Euler(0f, turn * 22.5f, 0f) * Vector3.forward * far + Vector3.up * up;
                        if (!MessOpen(eye) || !MessSees(eye, at)) continue;
                        int clear = 0;
                        for (int i = 0; i < 4; i++)
                            if (MessSees(eye, at + Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward * 1.5f)) clear++;
                        if (clear >= most) return true;
                    }
            eye = default;
            return false;
        }

        // A stain from 3 to 6 m away.
        private IEnumerator MessStain(string name, IEnumerable<Vector3> stains)
        {
            foreach (var at in stains)
            {
                if (!MessClear(at, out var eye, (3.5f, 2.8f), (4.3f, 3.2f), (2.8f, 2f))) continue;
                Info($"DATA M picture {name}: layer {MessLayer(at)}, {Vector3.Distance(eye, at):F1} m off");
                yield return MessPicture(name, eye, at);
                yield break;
            }
            Info($"DATA M picture {name}: no such stain with a clear view");
        }

        // Where a player stands 27 to 35 m off, past the clean-up's "near", and sees a place from head height.
        private static bool MessFar(Vector3 look, out Vector3 feet, out Vector3 eye)
        {
            foreach (float far in new[] { 31f, 28f, 34f })
                for (int turn = 0; turn < 16; turn++)
                {
                    var over = look + Quaternion.Euler(0f, turn * 22.5f, 0f) * Vector3.forward * far;
                    if (!Physics.Raycast(new Vector3(over.x, 600f, over.z), Vector3.down, out var hit, 700f, Disasters.Ground.Solid,
                                         QueryTriggerInteraction.Ignore) || Math.Abs(hit.point.y - look.y) > 2.5f) continue;
                    feet = hit.point;
                    var head = feet + Vector3.up * 1.7f;
                    // A little ahead, so the own head isn't in the picture.
                    eye = head + (look - head).normalized * 0.5f;
                    var side = Vector3.Cross(Vector3.up, look - eye).normalized * 1.2f;
                    if (MessSees(eye, look + Vector3.up * 0.3f) && MessSees(eye, look + side + Vector3.up * 0.3f)
                        && MessSees(eye, look - side + Vector3.up * 0.3f)) return true;
                }
            feet = eye = default;
            return false;
        }

        private IEnumerator MessPicture(string name, Vector3 eye, Vector3 look)
        {
            yield return Pin(eye, look);
            yield return Wait(0.6f);
            Info($"DATA M picture {name}: eye {eye:F1} looks at {look:F1}, level {ModSea.Level:F1}, {MessLeft()}");
            yield return Shot("mess-" + name);
        }

        private static bool MessGround(Vector3 over, out Vector3 at)
        {
            bool found = Physics.Raycast(over + Vector3.up * 2f, Vector3.down, out var hit, 5f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);
            at = found ? hit.point : default;
            return found;
        }

        // A stain put at a place, or the one that is there, once it has grown.
        private IEnumerator MessMud(string name, Vector3 at)
        {
            bool put = Wet.Dirt.Put(at);
            var near = Wet.Dirt.All.Select(s => s.Middle).Where(m => HangFlat(m, at) < 5f).OrderBy(m => HangFlat(m, at)).ToList();
            if (near.Count == 0)
            {
                Skip("M picture " + name, $"no stain at {at:F1}: " + (put ? "it went at once" : "Dirt.Put refused, no flat ground there"));
                yield break;
            }
            yield return Wait(4.5f);
            yield return MessStain(name, near);
        }

        private static string MessLayer(Vector3 at) =>
            Physics.Raycast(at + Vector3.up * 0.3f, Vector3.down, out var hit, 1f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                ? LayerMask.LayerToName(hit.collider.gameObject.layer) : "";

        private IEnumerator MessSection()
        {
            yield return F5Setup();
            double clean = Disasters.Tuning.Clean, after = FloodRun.AfterAtMost;
            var made = new List<Tracked>();
            var crates = new List<Wet.Debris.Piece>();
            _messErrors.Clear();
            EventHandler<LogEventArgs> hear = (_, e) =>
            {
                var text = e.Data?.ToString() ?? "";
                if (e.Level <= LogLevel.Error) _messErrors.Add(text);
            };
            Plugin.Write.LogEvent += hear;
            _messBack = () =>
            {
                Plugin.Write.LogEvent -= hear;
                Disasters.Tuning.Clean = clean;
                FloodRun.AfterAtMost = after;
                Unpin();
                foreach (var one in made)
                    if (one.Original) Despawn(one.Original);
            };
            try
            {
                var copies = new Dictionary<string, string>();
                yield return Snapshot("mess a", copies);
                yield return Snapshot("mess b", copies);
                yield return Teleport(F23Street);
                if (!F4Roof()) { Check("M a roof over y 50 near the street", false, "none within 80 m"); yield break; }
                var feet = Character().GetCenterFeetPosition().y;
                var street = new Vector3(F23Street.x, feet, F23Street.z);
                var way = new Vector3(10f, 0f, 4f).normalized;
                var side = new Vector3(-4f, 0f, 10f).normalized;
                string car = VehicleAddress(PlainCar);
                if (car == null) { Skip("M mess", "no car loaded to copy"); yield break; }
                yield return F23Make("M", car, street + way * 8f + Vector3.up * 0.3f, "own car", t => { if (t != null) made.Add(t); });
                var own = made.Count > 0 ? made[made.Count - 1] : null;
                if (own != null) LocalPc(0).GetPlayerControllerEmployment().SetPersonalVehicle(own.Original.GetComponent<PlayerVehicle>());
                yield return F23Make("M", car, street - way * 10f + Vector3.up * 0.3f, "parked car", t => { if (t != null) made.Add(t); });
                yield return F23Make("M", Barrel, street - way * 4f + side * 2f + Vector3.up * 0.3f, "loose barrel", t => { if (t != null) made.Add(t); });
                if (made.Count < 3) { Skip("M mess", "the things didn't appear"); yield break; }
                F5Stand(_f4Roof + Vector3.up * 0.5f);
                yield return Wait(3f);
                Tracked parked = made[1], loose = made[2];
                Vector3 parkedHome = parked.Original.transform.position, looseHome = loose.Original.transform.position;

                // ------------------------------------------------------------- the flood
                Disasters.Tuning.FloatTier = 2;
                Disasters.Tuning.Clean = 1;
                Settings.FloodSize.Value = FloodSize.Small;
                bool asked = FloodEvent.Summon(Presser, 1, FloodSize.Small, 1);
                yield return F5Wait("flood begins", () => FloodEvent.Run != null || !FloodEvent.Live, 5f, () => FloodEvent.Debug());
                var run = FloodEvent.Run;
                Check("M the flood starts", asked && run != null, FloodEvent.LastRefusal ?? "");
                if (run == null) yield break;
                yield return F5Wait("climb", () => run.Phase >= FloodPhase.Climb, 70f, () => FloodEvent.Debug());
                run.TestFast = 20;
                var high = new Outcome();
                yield return F5Wait("high", () => run.Phase >= FloodPhase.High, 30f, () => FloodEvent.Debug(), high);
                run.TestFast = 0;
                if (!high.Ok) { Check("M the flood reaches its high level", false, $"level {ModSea.Level:F2}"); yield break; }
                Disasters.Cost.Reset();
                foreach (float along in new[] { -3f, 2f, 6f })
                {
                    var at = street + way * along - side * 4f;
                    at.y = (float)ModSea.Surface(at.x, at.z) + 0.3f;
                    var piece = Wet.Debris.Put("crate", at);
                    if (piece != null) crates.Add(piece);
                }
                yield return Wait(10f);

                // M2, afloat
                var afloat = Wet.Bits.All.Where(b => !b.Lies).ToList();
                int close = afloat.Count(b => Math.Abs(b.At.y - (float)ModSea.Surface(b.At.x, b.At.z)) <= 0.15f);
                Check("M2 paper afloat at High: at least 30, 9 of 10 within 0.15 m of the surface", afloat.Count >= 30 && close >= afloat.Count * 0.9f,
                      $"{afloat.Count} afloat, {close} close");
                yield return MessPicture("7-paper-from-roof", _f4Roof + Vector3.up * 2f, street);

                // The camera on the street from before the sea is flat: nothing there moves while it is watched.
                var centre = street;
                if (!MessClear(centre, out var eye, (10f, 6f), (12f, 8f), (8f, 5f))) eye = street + new Vector3(0f, 9f, -12f);
                Info($"DATA M camera at {eye:F1} looks at {centre:F1}, open {MessOpen(eye)}, sees it {MessSees(eye, centre)}");
                FloodRun.AfterAtMost = 10;
                run.TestFast = 20;
                var half = new Outcome();
                yield return F5Wait("half dry", () => ModSea.Level <= feet + 0.15f, 25f, () => FloodEvent.Debug(), half);
                run.TestFast = 0;
                yield return MessPicture("1-half-dry", eye, centre);
                run.TestFast = 20;
                var flat = new Outcome();
                yield return F5Wait("flat", () => FloodEvent.Run == null || FloodEvent.Run.Phase >= FloodPhase.After, 30f, () => FloodEvent.Debug(), flat);
                float flatAt = Time.time;
                yield return Pin(eye, centre);

                // M4
                var over = new Outcome();
                yield return F5Wait("over", () => !FloodEvent.Live, 15f, () => $"{FloodEvent.Debug()}, putting back {Wet.HighWater.Putting}", over);
                var things = crates.Where(c => c.Root).ToList();
                Check("M4 the flood is over within 15 s of the flat sea, the mess stays and traffic is back",
                      over.Ok && things.Count == crates.Count && parked.Original && Wet.Guard.DueCount >= 1 && !Wet.WetTraffic.Stopped,
                      $"after {Time.time - flatAt:F1} s, {things.Count} of {crates.Count} crates, {MessLeft()}, traffic held {Wet.WetTraffic.Stopped}");

                // M1
                var player = Character().GetPlayerPosition();
                var stains = Wet.Dirt.All.Where(s => Vector3.Distance(s.Middle, player) <= 60f).ToList();
                var wrong = new List<string>();
                double top = Wet.Mess.Clock.Highest;
                foreach (var stain in Wet.Dirt.All)
                {
                    var mid = stain.Middle;
                    if (mid.y - 0.03f >= top - 0.3 || mid.y < 7.5f) wrong.Add($"height {mid.y:F2}");
                    if (Physics.Raycast(new Vector3(mid.x, 600f, mid.z), Vector3.down, out var sky, 700f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                        && sky.point.y > mid.y + 0.1f) wrong.Add($"under a roof at {mid:F0}");
                    foreach (var point in stain.Points)
                    {
                        if (!Physics.Raycast(point + Vector3.up * 0.5f, Vector3.down, out var hit, 1.5f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                        {
                            wrong.Add($"nothing under {point:F1}");
                            continue;
                        }
                        float lift = point.y - hit.point.y;
                        if (lift < 0.02f || lift > 0.04f) wrong.Add($"{lift * 100:F1} cm over {hit.collider.name} at {point:F1}");
                    }
                }
                Check("M1 stains where the water was: 8 within 60 m, none on a beach or under a roof, 2 to 4 cm over the ground",
                      stains.Count >= 8 && wrong.Count == 0, $"{stains.Count} near of {Wet.Dirt.Count}, highest {top:F1}; {wrong.Count} wrong: {string.Join("; ", wrong.Take(4))}");

                // M2, lying
                var lying = Wet.Bits.All.Where(b => !b.Going).ToList();
                var up = lying.Where(b => !Physics.Raycast(b.At + Vector3.up * 0.5f, Vector3.down, out var hit, 1.5f, Disasters.Ground.Solid,
                                                            QueryTriggerInteraction.Ignore) || Math.Abs(b.At.y - hit.point.y) > 0.05f).ToList();
                Check("M2 after the fall every paper left lies within 5 cm of the floor", lying.Count > 0 && up.Count == 0,
                      $"{lying.Count} left, {up.Count} off, " + string.Join("; ", up.Take(3).Select(b => Physics.Raycast(b.At + Vector3.up * 0.5f, Vector3.down, out var h, 3f,
                          Disasters.Ground.Solid, QueryTriggerInteraction.Ignore) ? $"{b.At:F2} floor {b.Floor:F2} lies {b.Lies}, under it {h.point.y:F2} {h.collider.name}" : $"{b.At:F2} nothing under it")));

                // Pictures of what it looks like, before anything goes.
                yield return MessPicture("2-street-dry", eye, centre);
                if (!MessClear(street, out var above, (12f, 25f), (8f, 25f), (16f, 24f))) above = street + new Vector3(0f, 25f, -12f);
                yield return MessPicture("9-overview", above, street);
                List<Vector3> ByNear() => Wet.Dirt.All.OrderBy(s => Vector3.Distance(s.Middle, street)).Select(s => s.Middle).ToList();
                // A street's collider is on the road's layer or one of the world's.
                bool Paved(Vector3 m) => MessLayer(m) != "Terrain" && MessLayer(m) != "" && Math.Abs(m.y - feet) < 0.5f;
                if (!ByNear().Any(Paved))
                    for (int i = 0; i < 60 && !ByNear().Any(Paved); i++)
                    {
                        var at = street + way * (i % 12 * 4f - 22f) + side * (i / 12 * 4f - 8f);
                        if (MessLayer(at) != "Terrain" && Wet.Dirt.Put(at)) Info($"DATA M picture 3-stain-asphalt: a stain put at {at:F1}");
                    }
                // A stain just put takes 4 s to grow.
                yield return Wait(4.5f);
                yield return MessStain("3-stain-asphalt", ByNear().Where(Paved).ToList());
                // Places of our own for the other pictures: the pavement by a kerb, clear of the crates, and in a house's shade.
                var sun = RenderSettings.sun;
                Vector3? kerb = null, shade = null;
                for (float r = 4f; r <= 30f && (kerb == null || shade == null); r += 1f)
                    for (int turn = 0; turn < 360; turn += 10)
                    {
                        if (!MessGround(street + Quaternion.Euler(0f, turn, 0f) * Vector3.forward * r, out var at)
                            || Math.Abs(at.y - feet) > 0.6f || !MessOpen(at + Vector3.up * 0.5f)
                            || crates.Any(c => c.Root && HangFlat(c.Root.transform.position, at) < 4f)) continue;
                        if (shade == null && sun && Physics.Raycast(at + Vector3.up * 0.2f, -sun.transform.forward, 80f, Disasters.Ground.Solid,
                                                                    QueryTriggerInteraction.Ignore)) shade = at;
                        if (kerb == null && Enumerable.Range(0, 8).Any(i =>
                                MessGround(at + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 1.5f, out var by)
                                && at.y - by.y > 0.08f && at.y - by.y < 0.35f)) kerb = at;
                    }
                if (kerb == null) Skip("M picture 5-kerb", "no open ground 1.5 m in from a kerb near the street");
                else yield return MessMud("5-kerb", kerb.Value);
                if (shade == null) Skip("M picture 6-shadow", sun ? "no open ground in shadow near the street" : "no sun");
                else yield return MessMud("6-shadow", shade.Value);

                // M3: a player really looking, too far off to keep anything by standing near.
                var look = street;
                Vector3 stand = default, head = default;
                bool stands = false;
                foreach (var one in new[] { street, street + way * 8f, street - way * 10f, street - side * 4f, street + side * 3f })
                {
                    if (!MessFar(one, out stand, out head)) continue;
                    look = one;
                    stands = true;
                    break;
                }
                var two = new List<Wet.Debris.Piece>();
                if (stands)
                {
                    F5Stand(stand + Vector3.up * 0.5f);
                    yield return Pin(head, look);
                    var across = Vector3.Cross(Vector3.up, look - head).normalized * 1.2f;
                    foreach (var at in new[] { look + across, look - across })
                    {
                        var piece = Wet.Debris.Put("crate", OnGround(at, 0.6f));
                        if (piece == null) continue;
                        two.Add(piece);
                        crates.Add(piece);
                    }
                    yield return Wait(4f);
                }
                Info($"DATA M3 player at {stand:F1}, {Vector3.Distance(stand, look):F1} m from {look:F1}, {two.Count} crates put");
                var watched = crates.Where(c => c.Root && c.Root.activeInHierarchy && MessInView(c.Root.transform.position))
                    .Select(c => c.Root.transform).Concat(new[] { own.Original.transform, parked.Original.transform }.Where(t => MessInView(t.position)))
                    .Select(t => (T: t, At: t.position)).ToList();
                int seen = watched.Count(w => crates.Any(c => c.Root && c.Root.transform == w.T));
                int before = Wet.Dirt.Count + Wet.Bits.Count + Wet.Debris.Count + Wet.WetTraffic.Wrecks + Wet.Guard.DueCount;
                Disasters.Tuning.Clean = 10;
                yield return Wait(15f);
                int now = Wet.Dirt.Count + Wet.Bits.Count + Wet.Debris.Count + Wet.WetTraffic.Wrecks + Wet.Guard.DueCount;
                var moved = watched.Where(w => !w.T || !w.T.gameObject.activeInHierarchy || Vector3.Distance(w.T.position, w.At) > 0.3f).ToList();
                Check("M3 watched from 27 to 35 m: nothing solid in view goes or moves, and something out of view was taken",
                      stands && seen > 0 && moved.Count == 0 && now < before,
                      $"stood {stands}, {watched.Count} watched ({seen} crates), {moved.Count} moved or gone, {before} left before and {now} after ({MessLeft()})");
                Disasters.Tuning.Clean = 1;

                // M8
                var cost = Disasters.Cost.Of(Disasters.Cost.Slot.Mess);
                double mean = cost.Calls > 0 ? cost.Ms / cost.Calls : 0, worst = Disasters.Cost.WorstOf(Disasters.Cost.Slot.Mess);
                Check("M8 the clean-up's cost: under 0.1 ms a call on average, under 5 ms at worst", cost.Calls > 0 && mean < 0.1 && worst < 5,
                      $"{cost.Calls} calls, mean {mean:F3} ms, worst {worst:F2} ms, its longest part {Disasters.Cost.WorstPart}");

                // M5
                var crate = crates.FirstOrDefault(c => c.Root && c.Root.activeInHierarchy);
                if (crate == null) Check("M5 a crate is left to stand by", false, MessLeft());
                else
                {
                    var at = crate.Root.transform.position;
                    var beside = at + new Vector3(8f, 0.5f, 0f);
                    F5Stand(beside);
                    yield return Pin(beside + Vector3.up * 1.5f, beside + new Vector3(8f, 8f, 0f));
                    Wet.Mess.Clock.Set(at.y, Time.fixedTime - 100);
                    yield return Wait(10f);
                    Check("M5 looked away from, 8 m off: the crate stays", crate.Root && crate.Root.activeInHierarchy,
                          $"{Vector3.Distance(Character().GetPlayerPosition(), at):F1} m off");
                }

                // M6
                var away = OnGround(street + new Vector3(0f, 0f, 70f), 0.5f);
                F5Stand(away);
                yield return Pin(away + Vector3.up * 2f, away + new Vector3(0f, 1f, 20f));
                var ownAt = own.Original.transform.position;
                bool ownStays = own.Original.transform.up.y > 0.7f && ownAt.y >= 6.5f;
                Disasters.Tuning.Clean = 20;
                var gone = new Outcome();
                bool Home(Tracked one, Vector3 home) =>
                    one.Original && Vector3.Distance(one.Original.transform.position, home) <= 0.3f;
                // A due thing whose place or home is in an unloaded part is the game's to hold: told, not failed. Ordinary
                // props may still be due, 10 at most (D144).
                bool Cleared() => Wet.Dirt.Count == 0 && Wet.Bits.Count == 0 && crates.All(c => !c.Root || !c.Root.activeInHierarchy)
                                  && Home(parked, parkedHome) && Home(loose, looseHome)
                                  && Wet.Guard.DueLines().Count(d => d.Loaded) <= 10;
                yield return Until(Cleared, 25f, gone);
                float ownMoved = Vector3.Distance(own.Original.transform.position, ownAt);
                var still = Wet.Guard.DueLines();
                foreach (var one in still) Info($"DATA M6 still due{(one.Loaded ? "" : " (unloaded)")}: {one.Line}");
                Check("M6 away: no stain, paper or crate is left, the parked car and the barrel are home, the own car stays",
                      gone.Ok && Home(parked, parkedHome) && parked.Original.transform.up.y > 0.7f && Home(loose, looseHome)
                      && (!ownStays || ownMoved <= 0.3f),
                      $"after {gone.Seconds:F1} s: {MessLeft()}, {still.Count(d => d.Loaded)} due in loaded parts "
                      + $"({still.FirstOrDefault(d => d.Loaded).Line}), parked {Vector3.Distance(parked.Original.transform.position, parkedHome):F2} m off, "
                      + $"barrel {Vector3.Distance(loose.Original.transform.position, looseHome):F2} m, own {ownMoved:F2} m (dry and upright {ownStays})");
                Disasters.Tuning.Clean = 1;
                yield return MessPicture("8-street-clean", eye, centre);

                // M7
                yield return Pin(eye, street);
                var spare = Wet.Debris.Put("crate", OnGround(street + side * 3f, 0.6f));
                bool stain7 = Wet.Dirt.Put(street);
                var body = loose.Original.GetComponent<DynamicObject>();
                bool due = body && Wet.Guard.LeftDue(body, looseHome + side * 3f + Vector3.up * 0.3f);
                yield return Wait(0.5f);
                bool set = spare != null && stain7 && due && Wet.Mess.Any && !FloodEvent.Live && !Wet.HighWater.On;
                string had = MessLeft();
                Engine.StopAll();
                yield return Wait(4f);
                int left = Wet.Dirt.Count + Wet.Bits.Count;
                var rest = new Outcome();
                yield return Until(() => !spare.Root.activeInHierarchy && Wet.Guard.DueCount == 0, 18f, rest);
                Check("M7 Stop all with only the mess left: stains gone in 4 s, the rest in 22 s, the button off after",
                      set && left == 0 && rest.Ok && !Wet.Mess.Any,
                      $"set {set} ({had}), {left} stains and paper after 4 s, rest {4 + rest.Seconds:F1} s: {MessLeft()}");

                // M9
                Check("M9 no error, few props lost, no exception", _messErrors.Count == 0 && _exceptions.Count == 0 && FewLost(),
                      $"{_messErrors.Count} lines {_messErrors.FirstOrDefault()}, {_exceptions.FirstOrDefault()}, lost {Wet.Guard.Lost}");
                Unpin();
                yield return Snapshot("mess c", copies);
                if (copies.Count < 3 || copies.Values.Any(v => v == null)) { Check("M9 three copies of the save", false); yield break; }
                var control = SaveDiff.Folders(copies["mess a"], copies["mess b"]);
                var bad = SaveDiff.Unexplained(SaveDiff.Folders(copies["mess b"], copies["mess c"]), control);
                Check("M9 the save differs only as a while in the world would", bad.Count == 0, string.Join("; ", bad.Take(6)));

                // Last: going there takes the street's stains with it.
                var grass = LandFloodEdge + new Vector3(6f, 0f, -6f);
                yield return Teleport(LandAt(grass));
                yield return MessMud("4-stain-grass", LandAt(grass));
                Unpin();
            }
            finally
            {
                RestoreMess();
                RestoreFlood5();
            }
        }
    }
}
