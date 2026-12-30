// Part "goo16crews", the checks of fix-5 part B: crews ready before the blow, on the streets, never idle, and nothing made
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
            float summoned = Time.time;
            var landed = new Dictionary<GooSites.Camp, float>();
            var started = new Dictionary<GooSites.Camp, float>();
            var ready = new HashSet<GooSites.Camp>();
            bool looked = false;
            while (Time.time - summoned < 300f && !(GooEvent.Live && GooEvent.Phase >= GooPhase.Tail))
            {
                foreach (var c in GooSites.Standing)
                {
                    if (c.Ready) ready.Add(c);
                    if (!ready.Contains(c)) continue;
                    if (!landed.ContainsKey(c) && GooCover.Lands?.Level(GooCover.Since, c.Def.Far) >= 0.5) landed[c] = Time.time;
                    if (!c.Ready && !started.ContainsKey(c)) started[c] = Time.time;
                }
                if (!looked && Time.time - summoned >= 35f)
                {
                    looked = true;
                    var there = GooSites.Standing.Where(c => Goo16Flat(c.Point, GooGate) <= 210f).ToList();
                    int hands = GooCrew.Workers.Count(w => w.Site != null && there.Contains(w.Site)),
                        working = GooCrew.Workers.Count(w => w.Site != null && w.Site.Ready && w.State == GooCrew.State.Work);
                    Goo16Log("ready");
                    Check("goo16crews C19 crews stand ready before the blow", there.Count >= 6 && hands >= 12 && working == 0,
                          $"35 s after the summon {there.Count} sites and {hands} workers within 210 m, {working} of the ready ones at work");
                }
                yield return Wait(0.5f);
            }
            tail.Ok = GooEvent.Live && GooEvent.Phase >= GooPhase.Tail;
            // Those whose goo came in the last seconds need their time too.
            yield return Wait(15f);
            foreach (var c in GooSites.Standing)
                if (ready.Contains(c) && !c.Ready && !started.ContainsKey(c)) started[c] = Time.time;
            var due = landed.Where(p => GooSites.Standing.Contains(p.Key) || started.ContainsKey(p.Key)).ToList();
            var late = due.Where(p => !started.TryGetValue(p.Key, out var at) || at - p.Value > 15f).ToList();
            Check("goo16crews C20 a ready crew starts within 15 s of its goo", due.Count > 0 && late.Count == 0,
                  $"{ready.Count} stood ready, goo came to {due.Count} of them, {late.Count} started late or not at all");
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
            var camp = GooSites.Standing.Where(c => !c.Finished && !c.Ready && c.Patches.Any(p => !p.Clean && !p.Pending))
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
                yield return Wait(25f);
                int crews = GooSites.Standing.Count(c => GooSites.CanSee(c.Point, 80f));
                yield return Shot($"crew-spot-{++at}");
                if (crews >= 2) full++;
                said.Add($"{crews}");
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
            Check("goo16crews C22 none made in front and open under 70 m", GooSites.FrontOpen == 0, $"{GooSites.FrontOpen} of {GooSites.Appeared}");
        }
    }
}
#endif
