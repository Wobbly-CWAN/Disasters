// Part "goo18one": one goo (scratch/disasters/nuclear/goocover/fix-5.md, Part A), one Normal leak, about 6 minutes. Pictures
// look-eye-065/045, look-above-065/045, look-puddle, hole-before, hole-after, bar-mopping; "DATA goo18one" lines carry the numbers. Test only, never in the mod.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Goo;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private IEnumerator Goo18OneSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo18one the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            double rate = GooClean.Rate;
            PatchGroup patch = null;
            try
            {
                patch = ModPatches.Group(this, "test goo18one keys " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                    postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check("goo18one the input patch applies", patch.Active, patch.Error);
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                GooClean.Rate = 0;
                GooEvent.Stop(false);
                yield return Teleport(GooGate);
                Puddles.Clear();
                var player = Net.LocalPlayers[0];
                yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 30f);
                if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Check("goo18one leak", false, GooEvent.LastRefusal); yield break; }
                var tail = new Outcome();
                yield return Until(() => GooEvent.Cleaning, 360f, tail);
                yield return Wait(20f);
                Check("goo18one leak", tail.Ok && GooCover.Rules != null, $"clean-up {tail.Ok}, phase {GooEvent.Phase}");
                yield return Teleport(GooGate);
                yield return Wait(4f);
                yield return Goo18Pops();

                yield return Goo18Look();
                yield return Goo18Feet();
                Goo18Walls();
                yield return Goo18Car();
                yield return Goo18Bar(player);
                yield return Goo18Memory();
                yield return Goo18Pace();
                yield return Wait(2f);
                GooSounds.ResetCounts();
                yield return Wait(6f);
                Check("goo18one B2 no pops after the end", !GooEvent.Live && GooSounds.Popped.Count == 0 && GooSounds.PopsSounding() == 0,
                      $"live {GooEvent.Live}, {GooSounds.Popped.Count} started, {GooSounds.PopsSounding()} sounding");
                Goo18Cost();
            }
            finally
            {
                KeysOf(0).Stick = 0f;
                Unpin();
                GooClean.Rate = rate;
                GooEvent.Stop(false);
                patch?.Harmony.UnpatchSelf();
                Goo23UnwatchPopups();
            }
        }

        // 30 s of the pops round a player with goo all round.
        private IEnumerator Goo18Pops()
        {
            GooSounds.ResetCounts();
            float began = Time.time, last = Time.time, heard = 0f, quiet = 0f, longest = 0f;
            int most = 0;
            while (Time.time - began < 30f)
            {
                yield return null;
                float step = Time.time - last;
                last = Time.time;
                int sounding = GooSounds.PopsSounding();
                most = Math.Max(most, sounding);
                if (sounding > 0) { heard += step; quiet = 0f; }
                else longest = Mathf.Max(longest, quiet += step);
            }
            var pops = GooSounds.Popped;
            int sameSource = 0, sameFile = 0, fewest = int.MaxValue;
            for (int i = 1; i < pops.Count; i++)
            {
                if (pops[i].Source == pops[i - 1].Source) sameSource++;
                if (pops[i].File == pops[i - 1].File) sameFile++;
            }
            foreach (float from in new[] { 0f, 5f, 10f })
                fewest = Math.Min(fewest, pops.Where(x => x.At - began >= from && x.At - began < from + 20f)
                    .Select(x => (Mathf.RoundToInt(x.Spot.x), Mathf.RoundToInt(x.Spot.z))).Distinct().Count());
            float share = heard / Mathf.Max(1f, last - began);
            int dry = pops.Count(x => x.Dry);
            Check("goo18one B1 the goo round the player pops from place to place",
                  fewest >= 3 && dry == 0 && sameSource == 0 && sameFile == 0 && most <= 2 && share >= 0.2f && share <= 0.45f && longest <= 4f,
                  FormattableString.Invariant($"{pops.Count} pops in 30 s, {fewest} places in 20 s at least, {dry} on no goo, {sameSource} same place and {sameFile} same file twice running, {most} at once, heard {share:P0} of the time, longest silence {longest:F1} s"));
        }

        private static Vector3 Goo18Up(Vector3 at) => at + Vector3.up * 0.05f;

        // A shown level spot of the cover near a place with this much goo on it (1 thin, 2 thick) and no puddle.
        private static Vector3? Goo18Spot(Vector3 near, int goo, float puddleFree = 2f) =>
            GooPool.CoverSpots(near, 80f).Where(p => GooPool.CoverUnder(Goo18Up(p), 0.6f) == goo && Puddles.Nearest(p, puddleFree) == null)
                .Select(p => (Vector3?)p).FirstOrDefault();

        // The heading with the most room round a spot, to walk or drive along.
        private static Vector3 Goo18Way(Vector3 spot)
        {
            var best = Vector3.forward;
            float most = -1f;
            for (int a = 0; a < 360; a += 45)
            {
                var way = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                float free = Physics.Raycast(spot + Vector3.up, way, out var hit, 30f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore) ? hit.distance : 30f;
                free += Physics.Raycast(spot + Vector3.up, -way, out hit, 30f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore) ? hit.distance : 30f;
                if (free > most) { most = free; best = way; }
            }
            return best;
        }

        private IEnumerator Goo18Look()
        {
            yield return Wait(3f);
            var stays = GooView.Stays;
            var names = new[] { "pool", "splat", "cover", "far", "wall" };
            var all = stays ? stays.GetComponentsInChildren<MeshRenderer>().Where(r => names.Any(n => r.name.EndsWith(" " + n))).ToList() : new List<MeshRenderer>();
            var other = all.Where(r => !GooPool.IsCoverLook(r.sharedMaterial)).Select(r => r.name).ToList();
            Check("goo18one O1 one material for all goo on the ground", all.Count > 0 && other.Count == 0,
                  $"{all.Count} drawn, {other.Count} with another material: {string.Join(", ", other.Distinct())}");
            int pools = GooPool.PoolsOnCover(out int covered);
            Check("goo18one O2 no pool mesh on the cover's tiles", covered > 0 && pools == 0 && Puddles.Count > 0,
                  $"{pools} of {covered} cover tiles show one, {Puddles.Count} puddles");
            var p = Puddles.List.Where(x => Puddles.Loaded(x) && x.Place.Normal.y > 0.95f)
                .OrderBy(x => (x.Place.Point - GooGate).sqrMagnitude).FirstOrDefault();
            if (p == null) yield break;
            // The body's shade both ways, at eye height and from above; the shipped one is put back.
            var gate = OnGround(GooGate);
            var way = Goo18Way(gate);
            float body = GooCover.Body;
            foreach (var (name, shade) in new[] { ("065", 0.65f), ("045", 0.45f) })
            {
                GooCover.Body = shade;
                GooPool.CoverGlow();
                yield return Wait(0.2f);
                yield return GtShot("look-eye-" + name, gate + Vector3.up * 1.7f, gate + way * 12f + Vector3.up * 0.5f);
                // 25 m over the point, looking down 60 degrees.
                yield return GtShot("look-above-" + name, gate - way * (25f / Mathf.Tan(60f * Mathf.Deg2Rad)) + Vector3.up * 25f, gate);
            }
            GooCover.Body = body;
            GooPool.CoverGlow();
            var eye = GooEye(p.Place.Point + Goo23Flat(GooGate - p.Place.Point).normalized * 9f + Vector3.up * 4f, null, p.Place.Point);
            yield return GtShot("look-puddle", eye, p.Place.Point);
            var hole = Goo18Spot(GooGate, 1, 12f) ?? Goo18Spot(GooGate, 2, 12f);
            if (hole == null) Check("goo18one O10 a mopped hole shows", false, "no spot 12 m from any puddle");
            else
            {
                var at = hole.Value;
                var back = GooEye(at + Goo23Flat(GooGate - at).normalized * 6f + Vector3.up * 3.5f, null, at);
                yield return GtShot("hole-before", back, at);
                float was = GooPool.CoverLeft(at, 1.5f);
                GooPool.CoverWipe(at, 2.5f, 255);
                yield return Wait(2f);
                yield return GtShot("hole-after", back, at);
                float left = GooPool.CoverLeft(at, 1.5f);
                int under = GooPool.CoverUnder(Goo18Up(at), 0.6f);
                Check("goo18one O10 a mopped hole shows", left == 0f && under == 0, FormattableString.Invariant($"left {was:F2} -> {left:F2} within 1.5 m, under it {under}"));
            }
            Unpin();
            var wide = Puddles.List.Count(x => Puddles.Loaded(x) && Goo16Flat(x.Place.Point, GooGate) <= 60f && x.Place.Radius > PuddleRules.DrawnMost);
            Check("goo18one O11 no puddle is drawn wider than a cover piece", GooPool.WidestExtra <= (float)PuddleRules.DrawnMost,
                  FormattableString.Invariant($"widest drawn {GooPool.WidestExtra:F2} m of {GooPool.ExtrasMade} drawn, {wide} loaded within 60 m of the gate are wider"));
        }

        // Back and forth over a spot; the slips, tints and the fastest the hip went.
        private IEnumerator Goo18Over(Vector3 spot, float stick, float seconds, float[] result)
        {
            var way = Goo18Way(spot);
            Character().GetRagdollController().Wakeup(true);
            GooPlace(spot - way * 6f + Vector3.up * 1.2f, GooHeading(way));
            yield return Wait(2f);
            int slips = GooTouch.Slipped, tints = GooHits.Tinted;
            var keys = KeysOf(0);
            float began = Time.time, fastest = 0f;
            var hip = Character().GetHipRigidbody();
            while (Time.time - began < seconds)
            {
                keys.Heading = GooHeading(Vector3.Dot(hip.position - spot, way) > 3f ? -way : Vector3.Dot(hip.position - spot, way) < -3f ? way
                                          : Quaternion.Euler(0f, keys.Heading, 0f) * Vector3.forward);
                keys.Stick = stick;
                fastest = Mathf.Max(fastest, Goo23Flat(hip.velocity).magnitude);
                yield return new WaitForFixedUpdate();
            }
            keys.Stick = 0f;
            result[0] = GooTouch.Slipped - slips;
            result[1] = GooHits.Tinted - tints;
            result[2] = fastest;
        }

        private IEnumerator Goo18Feet()
        {
            var thin = Goo18Spot(GooGate, 1, 8f);
            var thick = Goo18Spot(GooGate, 2, 8f);
            if (thin == null || thick == null) { Check("goo18one O3 thin goo acts", false, $"thin spot {thin.HasValue}, thick {thick.HasValue}"); yield break; }
            var walked = new float[3];
            var ran = new float[3];
            var deep = new float[3];
            yield return Goo18Over(thin.Value, 0.4f, 2f, walked);
            yield return Goo18Over(thin.Value, 1f, 12f, ran);
            yield return Wait(6f);
            yield return Goo18Over(thick.Value, 1f, 6f, deep);
            Info($"DATA goo18one speeds: walking {walked[2]:F1}, sprinting {Mathf.Max(ran[2], deep[2]):F1} m/s");
            Check("goo18one O3 thin goo tints and never trips a walker, a sprinter at most once in 12 s, thick goo does",
                  walked[0] == 0 && walked[1] > 0 && ran[0] <= 1 && deep[0] >= 1,
                  $"walking: {walked[0]} slips, {walked[1]} tints; sprinting 12 s: {ran[0]}; on thick: {deep[0]} slips in 6 s");
        }

        private void Goo18Walls()
        {
            // The top of a wall beside a roof with goo is the roof's: those with a floor just under them are left out.
            var high = GooPool.WallSpots().Where(p => Ground.Terrain(p.x, p.z, out var h) && p.y > h + 2.5
                && !(Physics.Raycast(p + Vector3.up * 0.1f, Vector3.down, out var floor, 1.3f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                     && floor.normal.y >= 0.7f)).Take(20).ToList();
            int onWall = 0;
            foreach (var p in high)
            {
                if (GooPool.CoverUnder(p, 0.9f) == 0) continue;
                onWall++;
                Info(FormattableString.Invariant($"DATA goo18one wall spot {p} acts: a piece with up {GooPool.UnderNy:F2}, {GooPool.UnderDy:F2} m under the spot"));
            }
            var roofs = GooPool.CoverSpots(GooGate, 150f).Where(p => Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out var hit, 1f, Disasters.Ground.Solid,
                QueryTriggerInteraction.Ignore) && hit.collider.gameObject.layer == LayerMask.NameToLayer("Building")).Take(20).ToList();
            int onRoof = roofs.Count(p => GooPool.CoverUnder(Goo18Up(p), 0.9f) != 0);
            // A panel's piece may hang over a ground piece far below, never within reach of it.
            Check("goo18one O4 walls don't act, roofs do", high.Count > 0 && onWall == 0 && (roofs.Count == 0 || onRoof > 0),
                  $"{onWall} of {high.Count} wall spots act, {onRoof} of {roofs.Count} roof spots");
        }

        private IEnumerator Goo18Car()
        {
            var thin = Goo18Spot(GooGate, 1, 30f);
            if (thin == null) { Check("goo18one O5 cars", false, "no thin spot 30 m from any puddle"); yield break; }
            var way = Goo18Way(thin.Value);
            yield return Board(thin.Value - way * 10f, way);
            if (!_driven) yield break;
            var bodies = _driven.GetComponentsInChildren<Rigidbody>().Where(b => !b.isKinematic).ToList();
            var go = Goo23Flat(_driven.transform.forward).normalized;
            var wiped = thin.Value + go * 16f;
            GooPool.CoverWipe(wiped, 1.5f, 255);
            float cleared = GooPool.CoverLeft(wiped, 1f);
            int greened = GooTouch.Greened, splats = GooTouch.CarSplats, percent = GooClean.Ledger.Percent;
            double strength = 0, soiled = GooClean.Ledger.Soiled;
            float began = Time.time, say = 0f;
            var from = _driven.transform.position;
            while (Time.time - began < 4f && _driven)
            {
                if (Time.time >= say)
                {
                    say = Time.time + 1f;
                    Info(FormattableString.Invariant($"DATA goo18one car at {Time.time - began:F0} s: seated {Presser.IsSeated}, {Goo23Flat(_driven.transform.position - from).magnitude:F1} m driven; {GooTouch.RidesSaid()}"));
                }
                foreach (var b in bodies) { b.WakeUp(); b.velocity = go * 12f + Vector3.up * b.velocity.y; }
                strength = Math.Max(strength, GooTouch.Strength);
                yield return new WaitForFixedUpdate();
            }
            float back = GooPool.CoverLeft(wiped, 1f);
            Check("goo18one O5 thin goo doses a car a third as much, and a green car soils what was cleaned",
                  GooTouch.Greened > greened && strength > 0 && back > cleared && percent - GooClean.Ledger.Percent <= 1,
                  FormattableString.Invariant($"green {GooTouch.Greened - greened}, strength {strength:F2}, {GooTouch.CarSplats - splats} splats, cleaned spot {cleared:F2} -> {back:F2}, soiled {GooClean.Ledger.Soiled - soiled:F2}, bar {percent} -> {GooClean.Ledger.Percent} %"));
            if (Presser.IsSeated == true && _driven) _driven.GetActionEnterExitInteract().RequestExit(LocalPc(0));
            yield return Wait(2f);
            _driven = null;
        }

        private IEnumerator Goo18Bar(ModPlayer player)
        {
            var spot = Goo18Spot(GooGate, 1, 30f) ?? Goo18Spot(GooGate, 2, 30f);
            if (spot == null) { Check("goo18one O6 the bar counts the cover", false, "no spot 30 m from any puddle"); yield break; }
            var way = Goo18Way(spot.Value);
            var held = new Outcome();
            GooMops.Made mop = null;
            yield return Goo23Grab(spot.Value - way * 2f, way, held, m => mop = m);
            double share = GooClean.Ledger.Share(player.NetworkId);
            int percent = GooClean.Ledger.Percent;
            Goo23WatchPopups();
            _goo23Popups = _goo23Popped = 0;
            float began = Time.time;
            KeysOf(0).Stick = 0.2f;
            yield return Wait(3f);
            yield return Shot("bar-mopping");
            yield return Wait(Mathf.Max(0f, 4.5f - (Time.time - began)));
            var keys = KeysOf(0);
            keys.Stick = 0f;
            float mopped = Time.time - began;
            // Read before anything else is mopped, then let go.
            double took = GooClean.Ledger.Share(player.NetworkId) - share;
            keys.Grab = keys.OneHand = false;
            yield return Wait(3f);
            Goo23UnwatchPopups();
            Check("goo18one O6 the bar counts the cover", held.Ok && took >= 2.5 && took <= 3.6 && _goo23Popups > 0 && GooClean.Ledger.Percent > percent,
                  FormattableString.Invariant($"held {held.Ok}, share +{took:F2} units in {mopped:F1} s, {_goo23Popups} popups of {_goo23Popped} %, bar {percent} -> {GooClean.Ledger.Percent} %"));
        }

        private IEnumerator Goo18Memory()
        {
            var spot = Goo18Spot(GooGate, 1) ?? Goo18Spot(GooGate, 2);
            if (spot == null) { Check("goo18one O7 memory", false, "no spot"); yield break; }
            GooPool.CoverWipe(spot.Value, 2.5f, 255);
            yield return Wait(1f);
            float before = GooPool.CoverLeft(spot.Value, 0.8f);
            int percent = GooClean.Ledger.Percent;
            var home = Character().GetPlayerPosition();
            yield return Teleport(City);
            yield return Wait(10f);
            yield return Teleport(home);
            var back = new Outcome();
            yield return Until(() => GooPool.CoverSpots(spot.Value, 20f).Count > 0, 60f, back);
            yield return Wait(2f);
            Info($"DATA goo18one memory: back {back.Ok} after {back.Seconds:F0} s, the tile: {GooPool.TileState(spot.Value)}");
            var spots = GooPool.CoverSpots(spot.Value, 20f);
            float after = GooPool.CoverLeft(spot.Value, 0.8f);
            Check("goo18one O7 a cleaned place stays cleaned when its tile has left and come back",
                  before == 0f && after == 0f && spots.Count > 0 && GooClean.Ledger.Percent >= percent,
                  FormattableString.Invariant($"left {before:F2} -> {after:F2}, {spots.Count} shown spots round it, bar {percent} -> {GooClean.Ledger.Percent} %"));
        }

        private IEnumerator Goo18Pace()
        {
            var ledger = GooClean.Ledger;
            double expected = ledger.AllLeft / Math.Max(1, ledger.Laid + ledger.CoverLaid) * GooPlan.DryTakes / 15, ahead = 0;
            GooClean.Rate = 15;
            float began = Time.time;
            while (GooEvent.Live && Time.time - began < 60f)
            {
                ahead = Math.Max(ahead, ledger.Ahead);
                yield return null;
            }
            float took = Time.time - began;
            GooClean.Rate = 0;
            Check("goo18one O8 alone it dries in 450 s, the crews counted inside", !GooEvent.Live && Math.Abs(took - expected) <= 2 && ahead <= GooPlan.CrewAhead + 0.2,
                  FormattableString.Invariant($"done in {took:F1} s at 15 times, {expected:F1} expected; {GooSites.Standing.Count} sites, ahead at most {ahead:F2}"));
        }

        private void Goo18Cost()
        {
            double us = GooPool.UnderLooks == 0 ? 0 : GooPool.UnderTicks * 1e6 / System.Diagnostics.Stopwatch.Frequency / GooPool.UnderLooks;
            Info($"DATA goo18one emits: {GooCover.Emits}, mean {(GooCover.Emits > 0 ? GooCover.MsSum / GooCover.Emits : 0):F2} ms, worst {GooCover.MsWorst:F2} ms");
            Timed("goo18one O9 the lookups are cheap", GooPool.UnderLooks > 0 && us < 10 && GooTouch.StepWorst < 0.3,
                  FormattableString.Invariant($"{GooPool.UnderLooks} lookups, mean {us:F1} us; touch step worst {GooTouch.StepWorst:F2} ms"));
        }
    }
}
#endif
