// Part "goo16crews", the checks of fix-5 part B: no crews before the blow, crews on the streets, never idle, and nothing made
// near a player. Pictures crew-spot-1..6 and crew-playtest. Test only, never in the mod.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Disasters.Goo;
using ModdingToolkit;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        /// <summary>Where the owner saw a crew standing idle.</summary>
        private static readonly Vector3 Goo16Playtest = new Vector3(-656f, 13f, -463f);

        // C19 and C20: from the summon until the tail. The player stands at the plant gate.
        private IEnumerator Goo16Ready(Outcome tail)
        {
            float summoned = Time.time, landed = -1f, came = -1f;
            int early = 0;
            while (Time.time - summoned < 300f && !(GooEvent.Live && GooEvent.Phase >= GooPhase.Tail))
            {
                if (!GooEvent.Erupted) early = Math.Max(early, GooTrucks.Count + GooCrew.Count + GooSites.Standing.Count);
                if (landed < 0f && GooEvent.OnGround > 0) landed = Time.time;
                if (came < 0f && GooCrew.Workers.Any(w => w.Site != null && Goo16Flat(w.Site.Point, GooGate) <= 210f)) came = Time.time;
                yield return Wait(0.5f);
            }
            tail.Ok = GooEvent.Live && GooEvent.Phase >= GooPhase.Tail;
            Goo16Log("tail");
            Check("goo16crews C19 no engine, worker or site before the chimneys blow", early == 0, $"{early} at most");
            Check("goo16crews C20 the first crew within 60 s of goo landing", landed >= 0f && came >= 0f && came - landed <= 60f,
                  $"goo down {(landed < 0f ? -1f : landed - summoned):F0} s after the summon, the first worker of a site within 210 m of the gate " +
                  $"{(came < 0f || landed < 0f ? -1f : came - landed):F0} s later");
        }

        // C23: a site's engine a player sat in is theirs. Taken 300 m from its site, left, and backs turned on it.
        private IEnumerator Goo16Taken()
        {
            var here = Character().GetPlayerPosition();
            var truck = GooTrucks.Trucks.Where(t => t.Object && t.Site != null && t.Vehicle)
                .OrderBy(t => (t.Object.transform.position - here).sqrMagnitude).FirstOrDefault();
            if (truck == null) { Check("goo16b C23 a player's engine stays", false, "no site engine"); yield break; }
            var engine = truck.Object.transform;
            yield return Teleport(engine.position + engine.right * 3f);
            Character().GetRagdollController().Wakeup(true);
            yield return Wait(2f);
            truck.Vehicle.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => Presser.IsSeated == true, 10f, seated);
            if (!seated.Ok) { Check("goo16b C23 a player's engine stays", false, "the player does not sit in the engine"); yield break; }
            var from = engine.position;
            var way = City - from;
            way.y = 0f;
            way.Normalize();
            var body = truck.Object.GetComponent<Rigidbody>();
            // In steps, so that the ground is there under it.
            for (int i = 1; i <= 10 && engine; i++)
            {
                var at = OnGround(from + way * (30f * i), 1.5f);
                body.velocity = body.angularVelocity = Vector3.zero;
                body.position = at;
                engine.position = at;
                yield return Wait(1f);
            }
            yield return Wait(3f);
            bool carried = engine && truck.Theirs && truck.Site == null;
            truck.Vehicle.GetActionEnterExitInteract().RequestExit(LocalPc(0));
            yield return Wait(2f);
            float off = -1f;
            if (engine)
            {
                var stand = OnGround(engine.position - way * 30f, 1.5f);
                yield return Teleport(stand);
                GooPlace(stand, GooHeading(-way));
                yield return Wait(20f);
                if (engine) off = Vector3.Distance(engine.position, Character().GetPlayerPosition());
            }
            Check("goo16b C23 a player's engine stays", carried && engine && GooTrucks.Trucks.Contains(truck),
                  $"theirs and off its site after the ride {carried}; there after 20 s with backs turned {(bool)engine}, {off:F0} m off, " +
                  $"{(engine ? Vector3.Distance(engine.position, from) : -1f):F0} m from where it stood");
        }

        // C24: a site engine's other hose held and sprayed for 30 s with the back to the engine.
        private IEnumerator Goo16Sprayed(string what, bool wiped)
        {
            string name = $"goo16b C24 an engine being sprayed from stays, {what}";
            var here = Character().GetPlayerPosition();
            var truck = GooTrucks.Trucks.Where(t => t.Object && t.Site != null && t.Object.GetComponentsInChildren<FireTruckHose>().Any(h => h != t.Site.Hose))
                .OrderBy(t => (t.Object.transform.position - here).sqrMagnitude).FirstOrDefault();
            if (truck == null) { Check(name, false, "no site engine with a free hose"); yield break; }
            var camp = truck.Site;
            var engine = truck.Object.transform;
            var hose = truck.Object.GetComponentsInChildren<FireTruckHose>().First(h => h != camp.Hose);
            var out_ = Vector3.ProjectOnPlane(hose.transform.position - engine.position, Vector3.up).normalized;
            yield return Teleport(hose.transform.position + out_ * 1.5f);
            Character().GetRagdollController().Wakeup(true);
            GooPlace(GooHit(hose.transform.position + out_ * 1.5f) + Vector3.up * 0.5f, GooHeading(out_));
            yield return Wait(2f);
            var hand = Character().GetPlayerBody().GetLeftHand();
            hand.ForceGrab(hose.gameObject, null, true);
            var keys = KeysOf(0);
            keys.OneHand = keys.Grab = true;
            yield return Wait(1.5f);
            bool held = hose && hose.IsPlayersGrabbing();
            if (wiped)
                foreach (var p in camp.Patches.ToArray()) GooPool.CoverWipe(p.At, p.R, 255);
            float began = Time.time;
            while (Time.time - began < 30f && engine && hose)
            {
                keys.Heading = GooHeading(out_);
                yield return Wait(0.5f);
            }
            bool stands = engine && hose && GooTrucks.Trucks.Contains(truck);
            keys.OneHand = keys.Grab = false;
            hand.ForceUngrab();
            Check(name, held && stands, $"held {held}; engine and hose there after 30 s {stands}, theirs {truck.Theirs}, site standing {GooSites.Standing.Contains(camp)}");
        }

        // C25: every engine about has its two by it while there is goo by it.
        private IEnumerator Goo16Manned(float seconds = 40f,
                                        string name = "goo16b C25 every engine has two or more workers within 12 m while goo is near it")
        {
            var seen = new Dictionary<GooTrucks.Made, (int Looked, int Manned)>();
            for (float began = Time.time; Time.time - began < seconds;)
            {
                yield return Wait(1f);
                foreach (var truck in GooTrucks.Trucks)
                {
                    if (truck.Theirs || !truck.Parked || !truck.Object) continue;
                    var at = truck.Object.transform.position;
                    if (!GooPool.GooNear(at, (float)TruckRules.KeepNear, out _)) continue;
                    int near = GooCrew.Workers.Count(w => w.Object && Vector3.Distance(w.Object.transform.position, at) <= 12f);
                    seen.TryGetValue(truck, out var one);
                    seen[truck] = (one.Looked + 1, one.Manned + (near >= TruckRules.CrewLeast ? 1 : 0));
                }
            }
            var judged = seen.Values.Where(v => v.Looked >= 10).ToList();
            Check(name,
                  judged.Count > 0 && judged.All(v => v.Manned >= 0.9 * v.Looked),
                  $"{judged.Count} engines: {string.Join(" ", judged.Select(v => $"{v.Manned}/{v.Looked}"))}");
        }

        // C13: from three places, every second for two minutes.
        private IEnumerator Goo16Idle()
        {
            var said = new List<string>();
            bool good = true;
            foreach (var (name, place) in new[] { ("gate", GooGate), ("city", City), ("playtest", Goo16Playtest) })
            {
                yield return Teleport(place);
                yield return Wait(20f);
                if (name == "playtest") yield return Shot("crew-playtest");
                int none = 0, most = 0;
                for (int i = 0; i < 120; i++)
                {
                    int idle = GooCrew.IdleInView(5f, 30f);
                    if (idle == 0) none++;
                    most = Math.Max(most, idle);
                    yield return Wait(1f);
                }
                Goo16Log("idle " + name);
                good &= none >= 115;
                said.Add($"{name} {none} of 120 without, {most} at most");
            }
            Check("goo16crews C13 no worker in view stands still while goo lies by it", good, string.Join("; ", said));
        }

        // C14: a site whose patches are wiped goes on to others, or packs up with none left near.
        private IEnumerator Goo16Wiped()
        {
            var here = Character().GetPlayerPosition();
            var camp = GooSites.Standing.Where(c => !c.Finished && c.Patches.Any(p => !p.Clean))
                .OrderBy(c => (c.Point - here).sqrMagnitude).FirstOrDefault();
            if (camp == null)
            {
                Check("goo16crews C14 a wiped site goes on", false, "no site with a patch");
                yield break;
            }
            var old = camp.Patches.ToArray();
            foreach (var p in old) GooPool.CoverWipe(p.At, p.R, 255);
            yield return Wait(30f);
            int busy = GooCrew.Workers.Count(w => w.Site == camp && (w.Patch != null && !old.Contains(w.Patch) || w.Target != null));
            bool around = GooCrew.GooAround(camp.Point, 60f, 4f, 1, new List<(Vector3, float)>(), out bool puddle) > 0 || puddle;
            Check("goo16crews C14 a wiped site goes on", busy > 0 || camp.Packing && !around || !GooSites.Standing.Contains(camp),
                  $"{busy} workers on new goo, packing {camp.Packing}, goo within 60 m {around}, still standing {GooSites.Standing.Contains(camp)}; " +
                  GooCrew.Debug(camp));
        }

        private static bool Goo16ByRoad(Vector3 at, float within) => RoadCache.Nearest(at, within, out _);

        // C15, C17, C18: from six places on streets, three by the plant and three in the city.
        private IEnumerator Goo16Spots()
        {
            int full = 0, sites = 0, byRoad = 0, odd = 0, at = 0;
            var said = new List<string>();
            var seen = new HashSet<GooSites.Camp>();
            foreach (var place in new[] { GooGate, new Vector3(-736f, 70.7f, -152f), Goo16Playtest, City, City + new Vector3(70f, 0f, 0f), City + new Vector3(0f, 0f, 70f) })
            {
                var way = Vector3.right;
                var from = place;
                if (GooFindStrip(place, 30f, out var start, out var along))
                {
                    from = start;
                    way = along;
                }
                yield return Teleport(from);
                GooPlace(OnGround(from, 1.5f), GooHeading(way));
                yield return Wait(15f);
                int crews = GooSites.Standing.Count(c => GooSites.CanSee(c.Point, 80f));
                yield return Shot($"crew-spot-{++at}");
                if (crews >= 2) full++;
                said.Add($"{crews}");
                var eye = Character().GetPlayerPosition();
                Info($"DATA goo16crews spot {at}: {GooSites.Standing.Count(c => Goo16Flat(c.Point, eye) <= 80f)} sites within 80 m, " +
                     $"{GooSites.Standing.Count(c => Goo16Flat(c.Point, eye) <= 130f)} within 130 m");
                foreach (var c in GooSites.Standing)
                {
                    if (!seen.Add(c)) continue;
                    sites++;
                    if (Goo16ByRoad(c.Point, 12f)) byRoad++;
                    bool hit = Physics.Raycast(c.Point + Vector3.up * 1.5f, Vector3.down, out var under, 3f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);
                    bool high = RoadCache.Nearest(c.Point, 60f, out var road) && Mathf.Abs(road.y - c.Point.y) > 4f;
                    if (!hit || Vector3.Angle(under.normal, Vector3.up) > 20f || under.collider.gameObject.layer == LayerMask.NameToLayer("Building") || high)
                    {
                        odd++;
                        Info($"DATA goo16crews odd site at {c.Point}: hit {hit}, slope {(hit ? Vector3.Angle(under.normal, Vector3.up) : -1f):F0}, " +
                             $"on {(hit ? under.collider.name : "nothing")}, far over or under its road {high}");
                    }
                }
            }
            Check("goo16crews C15 two crews in view from a street", full >= 5, $"crews in view within 80 m at the six places: {string.Join(", ", said)}");
            Check("goo16crews C17 the sites stand on the streets", sites > 0 && byRoad * 5 >= sites * 4, $"{byRoad} of {sites} within 12 m of a road");
            Check("goo16crews C18 no site on a roof, a steep slope or far from its road's height", odd == 0, $"{odd} of {sites}");
        }

        // C21 and C22: everything made in the whole part.
        private void Goo16Made(List<string> lines)
        {
            int made = 0, near = 0;
            foreach (var line in lines)
            {
                if (!line.Contains("goo made:")) continue;
                made++;
                int to = line.IndexOf(" m from the nearest player", StringComparison.Ordinal);
                if (to < 0) continue;
                int from = line.LastIndexOf(' ', to - 1);
                if (float.TryParse(line.Substring(from + 1, to - from - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var metres)
                    && metres >= 0f && metres < 20f && !line.Contains("hidden"))
                {
                    near++;
                    Info("DATA goo16crews made near: " + line);
                }
            }
            Check("goo16crews C21 nothing is made nearer than 20 m, 15 behind a wall", made > 0 && near == 0 && GooSites.LeastAppear >= 15f,
                  $"{made} made, {near} under 20 m without hidden, the nearest {GooSites.LeastAppear:F0} m");
            Check("goo16crews C22 none made in front and open under 50 m", GooSites.FrontOpen == 0, $"{GooSites.FrontOpen} of {GooSites.Appeared}");
        }
    }
}
#endif
