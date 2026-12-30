// The meltdown's short release check, run by Mode = compat (K10) and Mode = gpshort (M1), about 4 minutes: one Normal leak
// from the menu with everything on, as a player has it, then "Stop all". It asks only whether each thing works at all; the
// amounts and timings have the goo parts' own tests. Pictures <id>-goo-plant and <id>-goo-near. Both editions and every
// game version, so it has its own small helpers: the goo parts' are Steam only.
using System;
using System.Collections;
using System.Linq;
using Disasters;
using Disasters.Goo;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;
using Sky = Disasters.Storm;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static readonly Vector3 GsGate = new Vector3(-736f, 74f, -161f);
        private int _gsMost;
        private bool _gsHeld;

        private IEnumerator ShortMeltdown(string id)
        {
            var ready = new Outcome();
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 60f, looks);
            Check($"{id} the looks are loaded", looks.Ok);
            yield return Until(() => Character() && !Character().IsDead(), 30f, ready);
            Check($"{id} the player is alive for the meltdown", ready.Ok);
            if (!ready.Ok) yield break;
            bool off = Sky.Off, cover = GooCover.On, sites = SiteRules.On, noTrucks = GooTrucks.Off;
            double rate = GooClean.Rate;
            int exceptions = _exceptions.Count, shaders = _shaderErrors;
            PatchGroup patch = null;
            _gsMost = 0;
            try
            {
                // Everything on, as a player has it.
                Sky.Off = false;
                GooCover.On = SiteRules.On = true;
                GooTrucks.Off = false;
                GooClean.Rate = 1;
                patch = ModPatches.Group(this, "test short meltdown keys " + (++_groups), g =>
                    g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check($"{id} the stick patch applies", patch.Active, patch.Error);
                yield return Teleport(GsGate);
                var player = PlayerAt(0);
                var free = new Outcome();
                yield return Until(() => GooEvent.Refusal(player) == null, 40f, free);
                int begun = GooEvent.Begun;
                yield return PressButton(GooTexts.Button);
                yield return Until(() => GooEvent.Live, 5f, new Outcome());
                Check($"{id} the meltdown starts from the menu", GooEvent.Live && GooEvent.Begun == begun + 1,
                      GooEvent.LastRefusal ?? GooEvent.Refusal(player) ?? "");
                if (!GooEvent.Live) yield break;

                var alarm = new Outcome();
                yield return Until(() => GooAlarm.Voices > 0 && GooAlarm.Level > 0f, 20f, alarm);
                Check($"{id} the alarm's speakers play", alarm.Ok,
                      $"{GooAlarm.Voices} channels, level {GooAlarm.Level:F3}, sirens wanted {Sirens.Wanted}, recordings {OwnSounds.Ready}");

                var landed = new Outcome();
                int early = 0;
                yield return Until(() =>
                {
                    if (!GooEvent.Erupted) early = Math.Max(early, GooTrucks.Count + GooCrew.Count + GooSites.Standing.Count);
                    return GooEvent.OnGround > 0 && Puddles.Count > 0;
                }, 90f, landed);
                Check($"{id} no crew or engine before the chimneys blow", early == 0, $"{early} at most");
                Check($"{id} goo lands", landed.Ok, $"{GooEvent.Launched} launched, {GooEvent.OnGround} on the ground, {Puddles.Count} puddles");
                yield return Wait(8f);
                GsCount();
                var plant = new Vector3((float)GooPlan.PlantX, 74f, (float)GooPlan.PlantZ);
                yield return Pin(plant + new Vector3(75f, 85f, 190f), plant + Vector3.up * 40f);
                yield return Wait(1f);
                yield return PinnedShot($"{id}-goo-plant");
                Unpin();
                ShowUi(true);

                var clean = new Outcome();
                yield return Until(() => !GooEvent.Live || GooEvent.Cleaning, 170f, clean);
                Check($"{id} the clean-up begins", GooEvent.Cleaning, $"{GooEvent.Phase} at age {GooEvent.Age:F0}, broken {GooEvent.Broken}");
                if (!GooEvent.Cleaning) yield break;
                GooSounds.ResetCounts();
                GsCount();
                yield return Teleport(GsGate);

                int tiles = GooPool.CoverTiles, meshes = GsRenderers().Count(r => r.name.EndsWith(" cover"));
                Check($"{id} the cover draws", tiles > 0 && GooCover.Emits > 0 && meshes > 0,
                      $"{tiles} tiles, {GooCover.Emits} meshes built, {meshes} drawn");
                GsShaders(id);

                var spots = GooPool.CoverSpots(Character().GetPlayerPosition(), 80f)
                    .Where(p => GooPool.CoverUnder(p + Vector3.up * 0.05f, 0.6f) != 0).Take(3).ToList();
                if (spots.Count == 0)
                {
                    var from = Character().GetPlayerPosition();
                    spots = Puddles.List.Where(Puddles.Loaded).Select(p => p.Place.Point).OrderBy(p => (p - from).sqrMagnitude).Take(3).ToList();
                }
                Check($"{id} there is goo to stand on", spots.Count > 0);
                if (spots.Count == 0) yield break;
                int tinted = GooHits.Tinted;
                var green = new Outcome();
                var spot = spots[0];
                foreach (var one in spots)
                {
                    spot = one;
                    GsPlace(spot + Vector3.up * 1.2f, 0f);
                    yield return Until(() => GooHits.Tinted > tinted, 6f, green);
                    if (green.Ok) break;
                }
                Check($"{id} a player on goo is tinted", green.Ok, $"{GooHits.Tinted - tinted} tints at {spot:F1}");

                yield return GsMop(id, player, spot);
                GsCount();

                var crews = new Outcome();
                yield return Until(() => { GsCount(); return _gsMost > 0; }, 20f, crews);
                Check($"{id} a crew or an engine is made", _gsMost > 0,
                      $"{GooTrucks.Count} engines, {GooCrew.Count} workers, {GooSites.Standing.Count} sites now, {_gsMost} engines and workers at most");
                var popped = new Outcome();
                yield return Until(() => GooSounds.Popped.Count > 0, 12f, popped);
                Check($"{id} the bubble pops play", popped.Ok, $"{GooSounds.Popped.Count} pops, {GooSounds.PopsSounding()} sounding");

                yield return PressButton("Stop all");
                var over = new Outcome();
                yield return Until(() => !GooEvent.Live && Puddles.Count == 0 && GooPool.CoverTiles == 0 && GooAlarm.Voices == 0
                                         && GooSounds.PopsSounding() == 0, 20f, over);
                Check($"{id} Stop all ends the meltdown", over.Ok,
                      $"live {GooEvent.Live}, {Puddles.Count} puddles, {GooPool.CoverTiles} tiles, alarm {GooAlarm.Voices}, pops {GooSounds.PopsSounding()}");
                // Engines, crews and mops by the player, or in front of them, stay until they have left.
                yield return Teleport(City);
                var gone = new Outcome();
                yield return Until(() => GooTrucks.Count == 0 && GooCrew.Count == 0 && GooMops.Count == 0 && GooSites.Standing.Count == 0
                                         && GsLeft().Length == 0, 25f, gone);
                Check($"{id} Stop all removes everything the meltdown made", gone.Ok,
                      $"{GooTrucks.Count} engines, {GooCrew.Count} workers, {GooMops.Count} mops, {GooSites.Standing.Count} sites, left: {GsLeft()}");
                Check($"{id} no shader errors in the meltdown", _shaderErrors == shaders, _shaderError ?? "");
                Check($"{id} no exception in the meltdown", _exceptions.Count == exceptions && !GooEvent.Broken,
                      _exceptions.Skip(exceptions).FirstOrDefault() ?? $"the leak broke {GooEvent.Broken}");
            }
            finally
            {
                GsLetGo();
                patch?.Harmony.UnpatchSelf();
                GooEvent.Stop(false);
                GooClean.Rate = rate;
                GooCover.On = cover;
                SiteRules.On = sites;
                GooTrucks.Off = noTrucks;
                Sky.Off = off;
                Unpin();
                ShowUi(true);
            }
        }

        // A mop of the ones the clean-up laid, brought to the goo and into the left hand, then walked to and fro until the
        // player's share of the bar rises.
        private IEnumerator GsMop(string id, ModPlayer player, Vector3 spot)
        {
            var laid = new Outcome();
            yield return Until(() => GooMops.Mops.Any(m => m.Object), 15f, laid);
            Check($"{id} a mop is laid out", laid.Ok, $"{GooMops.Count} mops");
            if (!laid.Ok) yield break;
            var mop = GooMops.Mops.First(m => m.Object).Object;
            var way = Vector3.forward;
            var stand = spot - way * 1.2f;
            var character = Character();
            character.GetRagdollController().Wakeup(true);
            GsPlace(stand + Vector3.up * 0.5f, 0f);
            var by = stand + way * 0.6f + Vector3.up * 0.8f - mop.transform.position;
            // All of them worked out before any is set: the parts may be parent and child.
            var parts = mop.GetComponentsInChildren<Rigidbody>().Select(b => (Body: b, At: b.position + by)).ToList();
            foreach (var (body, at) in parts)
            {
                body.position = body.transform.position = at;
                if (!body.isKinematic) body.velocity = body.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
            yield return Wait(1f);
            var hand = character.GetPlayerBody().GetLeftHand();
            ModInterop.Call(ModInterop.Method(typeof(RagdollHandJoint), "ForceGrab", typeof(GameObject)), hand, mop, null, true);
            _gsHeld = true;
            var keys = KeysOf(0);
            keys.OneHand = keys.Grab = true;
            yield return Wait(1.5f);
            bool held = mop && GooMops.Holder(mop) != null;
            Check($"{id} the mop is in the hand", held);
            double share = GooClean.Ledger.Share(player.NetworkId);
            int percent = GooClean.Ledger.Percent;
            var here = character.GetPlayerPosition();
            yield return Pin(here + new Vector3(3.5f, 3.5f, -5f), here);
            yield return Wait(0.5f);
            yield return PinnedShot($"{id}-goo-near");
            Unpin();
            ShowUi(true);
            float began = Time.time;
            while (Time.time - began < 20f && GooClean.Ledger.Share(player.NetworkId) - share < 0.2)
            {
                keys.Heading = (int)((Time.time - began) / 2f) % 2 == 0 ? 0f : 180f;
                keys.Stick = 0.25f;
                yield return Wait(0.25f);
            }
            keys.Stick = 0f;
            double took = GooClean.Ledger.Share(player.NetworkId) - share;
            Check($"{id} the mop raises the clean-up bar", held && took > 0 && Disasters.Goo.GooBar.Count > 0 && GooClean.Ledger.Percent >= percent,
                  $"the player's share +{took:F2}, bar {percent} -> {GooClean.Ledger.Percent} %, {Disasters.Goo.GooBar.Count} bars");
            GsLetGo();
        }

        private void GsLetGo()
        {
            foreach (var keys in ClimbKeys.Values) { keys.Stick = 0; keys.Jump = keys.Grab = keys.OneHand = false; }
            if (!_gsHeld) return;
            _gsHeld = false;
            var character = Character();
            if (character) character.GetPlayerBody().GetLeftHand().ForceUngrab();
        }

        private static void GsPlace(Vector3 at, float heading)
        {
            var character = Character();
            character.SetPlayerPositionAndRotation(at, Quaternion.Euler(0f, heading, 0f), true);
            KeysOf(0).Heading = heading;
        }

        private void GsCount() => _gsMost = Mathf.Max(_gsMost, GooTrucks.Count + GooCrew.Count);

        // The mod's goo objects that show: everything it draws for the leak is under a root of this name.
        private static Renderer[] GsRenderers() =>
            Object.FindObjectsOfType<Renderer>().Where(r => r.enabled && r.transform.root.name.StartsWith("Disasters goo")).ToArray();

        private void GsShaders(string id)
        {
            var drawn = GsRenderers();
            var bad = drawn.SelectMany(r => r.sharedMaterials.Where(m => m && (!m.shader || !m.shader.isSupported
                                                                           || m.shader.name == "Hidden/InternalErrorShader"))
                                             .Select(m => $"{r.name}: {m.name} ({(m.shader ? m.shader.name : "no shader")})"))
                                 .Distinct().ToList();
            var wet = GooView.WetLook;
            string said = GooView.Fallbacks;
            Check($"{id} the goo's shaders load", drawn.Length > 0 && bad.Count == 0 && wet && wet.shader.name == "Standard"
                                                  && said.Contains("broken:;") && !TruckPaint.Broken,
                  $"{drawn.Length} drawn, bad: {string.Join(", ", bad.Take(5))}; engines' paint broken {TruckPaint.Broken}; {said}");
        }

        // What still shows or walks of the meltdown, by name; "" for nothing.
        private static string GsLeft()
        {
            var shown = GsRenderers().Where(r =>
            {
                var mesh = r.GetComponent<MeshFilter>();
                return !mesh || mesh.sharedMesh && mesh.sharedMesh.vertexCount > 0;
            }).Select(r => r.name);
            var made = Object.FindObjectsOfType<GameObject>().Where(o => o.name == "Disasters goo sign" || o.name == "Disasters goo worker")
                .Select(o => o.name);
            return string.Join(", ", shown.Concat(made).GroupBy(n => n).Select(g => $"{g.Count()} x {g.Key}").Take(8));
        }
    }
}
