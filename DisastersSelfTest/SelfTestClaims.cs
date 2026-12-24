// Mode = claims: what a tornado tells other mods it holds (the toolkit's ModPhysics claims). A watcher runs through the whole
// launch and compares the claims with what is really lifted after every physics step (CL1 to CL5). AirFly goes first (leave it
// out with Skip = airfly), then sections that exist already, then CL6 to CL8. The watcher also runs with Mode = airfly.
// Mode = claims-short has the flights and B56 three times only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const string OurName = "DisastersSelfTest";

        // One body we have claimed, by the mod's own account.
        private sealed class Claimed
        {
            internal Rigidbody Body;
            internal string Reason;
            internal float At;
        }

        private readonly Dictionary<int, Claimed> _claimed = new Dictionary<int, Claimed>();
        private readonly HashSet<PlayerVehicle> _claimedAircraft = new HashSet<PlayerVehicle>();
        // The self-test's own claims (CL6).
        private readonly List<ModClaim> _ours = new List<ModClaim>();
        private bool _claimsOn, _flew;
        // Aircraft released with a pilot and working controls, and player claims on someone in a seat.
        private int _airBack, _seatedClaims;
        private int _claimSteps, _claimsOpened, _claimsClosed, _playerClaims, _playerFalling, _mostClaims, _drivenClaims, _drivenAloft;
        private int _cl1, _cl2, _cl3;
        private string _cl1First, _cl2First, _cl3First, _watcherError;
        private double _worstStep;

        private static readonly HashSet<string> Told = new HashSet<string>();

        private static void Wrong(ref int count, ref string first, string what)
        {
            count++;
            string line = $"at {Time.fixedTime:F2} s: {what}";
            first = first ?? line;
            if (Told.Count < 40 && Told.Add(what)) Info("DATA claims mismatch " + line);
        }

        private void ClaimsOn()
        {
            if (_claimsOn) return;
            _claimsOn = true;
            KitProbe.ClaimsStepReset();
            ModPhysics.Claimed += OnClaimed;
            ModPhysics.Released += OnReleased;
            StartCoroutine(ClaimWatcher());
        }

        private void ClaimsOff()
        {
            if (!_claimsOn) return;
            _claimsOn = false;
            ModPhysics.Claimed -= OnClaimed;
            ModPhysics.Released -= OnReleased;
        }

        private void RestoreClaims()
        {
            ClaimsOff();
            ScansOff();
            ObjectCatch.TestMove = null;
            DisposeOurs();
        }

        private void DisposeOurs()
        {
            foreach (var claim in _ours) claim.Dispose();
            _ours.Clear();
        }

        private void OnClaimed(ModClaimEvent e)
        {
            if (!ReferenceEquals(e.Mod, Plugin.Instance) || !e.Body) return;
            _claimsOpened++;
            _claimed[e.Body.GetInstanceID()] = new Claimed { Body = e.Body, Reason = e.Reason, At = Time.fixedTime };
            if (e.Player != null || e.Body.GetComponent<PlayerVehicle>()) Info($"DATA claim opened {e.Body.name} at {Time.fixedTime:F2} s, {e.Velocity.magnitude:F0} m/s");
            if (e.Player != null) { _playerClaims++; if (e.Player.IsSeated == true) _seatedClaims++; return; }
            var owner = e.Body.GetComponentInParent<WorldDynamicObject>();
            if (owner && ObjectCatch.Copies.ContainsKey(owner.GetInstanceID()))
                Wrong(ref _cl1, ref _cl1First, $"claimed {owner.gameObject.name}, which the game has replaced");
            var vehicle = e.Body.GetComponent<PlayerVehicle>();
            if (!vehicle) return;
            if (Aircraft.Is(vehicle)) _claimedAircraft.Add(vehicle);
            if (vehicle == _driven) _drivenClaims++;
        }

        private void OnReleased(ModClaimEvent e)
        {
            if (!ReferenceEquals(e.Mod, Plugin.Instance)) return;
            _claimsClosed++;
            if (!e.Body)
            {
                // Destroyed: all there is to go by is that one of those we had is gone.
                foreach (var pair in _claimed)
                    if (!pair.Value.Body) { _claimed.Remove(pair.Key); break; }
                return;
            }
            _claimed.Remove(e.Body.GetInstanceID());
            if (e.Player != null || e.Body.GetComponent<PlayerVehicle>()) Info($"DATA claim closed {e.Body.name} at {Time.fixedTime:F2} s, {e.Velocity.magnitude:F0} m/s");
            if (e.Player != null)
            {
                // The claim ends at the throw, while the fall is still held back.
                if (Caught(e.Player.NetworkId)?.FallUntil > 0) _playerFalling++;
                return;
            }
            var vehicle = e.Body.GetComponent<PlayerVehicle>();
            if (!vehicle) return;
            var owner = vehicle.GetWorldDynamicObject();
            if (vehicle == _driven && owner && ObjectCatch.Holding(owner.GetInstanceID())) _drivenAloft++;
            if (!Aircraft.Is(vehicle) || !vehicle.gameObject.activeInHierarchy || !vehicle.GetDriverPlayerController()) return;
            if (vehicle.IsVehicleEnabled()) _airBack++;
            else Wrong(ref _cl3, ref _cl3First, $"{vehicle.name} released with its controls off and a pilot in it");
        }

        private IEnumerator ClaimWatcher()
        {
            var step = new WaitForFixedUpdate();
            while (_claimsOn)
            {
                yield return step;
                if (!_claimsOn) yield break;
                try { LookAtClaims(); }
                catch (Exception e) { _watcherError = _watcherError ?? e.ToString(); }
            }
        }

        private static bool OursOn(Rigidbody body) =>
            ModPhysics.IsClaimed(body, out var by, out _) && ReferenceEquals(by, Plugin.Instance);

        // After a physics step: the claims against what is lifted.
        private void LookAtClaims()
        {
            _claimSteps++;
            int expected = Aircraft.Claimed;
            // Something destroyed or switched off in this step is let go of in the next: not judged until then.
            bool gone = false;
            foreach (var held in ObjectCatch.Entries.Values)
            {
                if (!held.Main || !held.Owner || !held.Owner.gameObject.activeInHierarchy) { gone |= held.Lifted; continue; }
                if (held.Lifted)
                {
                    if (!held.Air) expected++;
                    if (!OursOn(held.Main)) Wrong(ref _cl1, ref _cl1First, $"{held.Owner.gameObject.name} is lifted without our claim");
                }
                // A thrown aircraft keeps its claim until it has its controls back, whatever drags it meanwhile.
                else if ((!held.Air || !Aircraft.Coming(held.Vehicle)) && OursOn(held.Main))
                    Wrong(ref _cl1, ref _cl1First, $"{held.Owner.gameObject.name} is claimed and not lifted");
            }
            foreach (var player in Net.LocalPlayers)
            {
                if (!PlayerCatch.Entries.TryGetValue(player.NetworkId, out var local)) continue;
                var controller = ModInterop.As<PlayerController>(player.GameController);
                var character = controller != null ? controller.GetPlayerCharacter() : null;
                var hip = character ? character.GetHipRigidbody() : null;
                bool lifted = local.State.State == PlayerState.Lifted;
                if (lifted) expected++;
                if (hip && lifted != OursOn(hip))
                    Wrong(ref _cl1, ref _cl1First, $"player {player.NetworkId}: lifted {lifted}, claimed {!lifted}");
            }
            _mostClaims = Math.Max(_mostClaims, Claims.Count);
            if (!gone && Claims.Count != expected) Wrong(ref _cl2, ref _cl2First, $"{Claims.Count} claims, {expected} lifted");
            foreach (var vehicle in _claimedAircraft)
            {
                if (!vehicle || !vehicle.gameObject.activeInHierarchy || !vehicle.GetDriverPlayerController() || vehicle.IsVehicleEnabled()) continue;
                var body = vehicle.GetComponent<Rigidbody>();
                if (body && !_claimed.ContainsKey(body.GetInstanceID()))
                    Wrong(ref _cl3, ref _cl3First, $"{vehicle.name} has a pilot, its controls off and no claim");
            }
            // Aircraft by what they do, not by the mod's own count.
            foreach (var one in _claimed.Values)
            {
                var craft = one.Body ? one.Body.GetComponent<PlayerVehicle>() : null;
                if (!craft || !craft.gameObject.activeInHierarchy || !Aircraft.Is(craft)) continue;
                var owner = craft.GetWorldDynamicObject();
                if (owner && ObjectCatch.Entries.TryGetValue(owner.GetInstanceID(), out var held) && held.Lifted) { one.At = Time.fixedTime; continue; }
                if (!Aircraft.Coming(craft)) Wrong(ref _cl1, ref _cl1First, $"{craft.name} is claimed, neither lifted nor on its way down");
                // The controls come back 5.5 s after the throw at the latest.
                else if (Time.fixedTime - one.At > 7f) Wrong(ref _cl3, ref _cl3First, $"{craft.name} is still claimed 7 s after the throw");
            }
            // Over 5 s, so one slow step says nothing.
            if (ObjectCatch.Steps >= 250) _worstStep = Math.Max(_worstStep, ObjectCatch.StepMs / ObjectCatch.Steps);
        }

        private void ClaimsReport()
        {
            Info($"DATA claims: {_claimsOpened} opened, {_claimsClosed} closed, {_playerClaims} of players, most at once {_mostClaims}, " +
                 $"{_claimedAircraft.Count} aircraft, {_claimSteps} steps");
            Check("CL1 what is lifted is claimed by us, and nothing that is only dragged", _claimsOpened > 0 && _cl1 == 0, $"{_cl1} mismatches, first {_cl1First}");
            Check("CL2 the claims matched in every step", _watcherError == null && _claimSteps > 0 && _cl2 == 0,
                  _watcherError ?? $"{_claimSteps} steps, {_cl2} mismatches, first {_cl2First}");
            if (!_flew)
            {
                // CL1 and CL2 above say nothing about aircraft then.
                Skip("CL1 to CL3 for aircraft", "no flight started");
            }
            else
            {
                Check("CL1 and CL2 had aircraft to look at", _claimedAircraft.Count > 0, $"{_claimedAircraft.Count} aircraft claimed");
                Check("CL3 aircraft have their controls back when the claim ends", _cl3 == 0 && _airBack > 0,
                      $"{_airBack} released with a pilot and working controls, {_cl3} mismatches, first {_cl3First}");
            }
            Info($"DATA CL5 worst storm mean {_worstStep:F3} ms a step, toolkit claims {KitProbe.ClaimsStepMeanMs():F3} ms a step, most claims {_mostClaims}");
            Check("CL5 cost", _worstStep > 0 && _worstStep < 1.0, $"{_worstStep:F3} ms");
        }

        // CL4: after a section, once nothing is busy.
        private IEnumerator Claimless(string id)
        {
            var done = new Outcome();
            yield return Until(() => !ObjectCatch.Busy, 100f, done);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Check($"CL4 {id}: no claim left", done.Ok && Claims.Count == 0 && Claims.Forgotten == 0 && _claimed.Count == 0,
                  $"busy {!done.Ok}, open {Claims.Count}, closed by the net {Claims.Forgotten}, claimed and not released {_claimed.Count}");
        }

        private IEnumerator AirFlyClaimless()
        {
            if (_flew) yield return Claimless("airfly");
            else Skip("CL4 airfly: no claim left", "no flight started");
        }

        private IEnumerator AirFlyWatched()
        {
            ClaimsOn();
            yield return AirFly();
            yield return AirFlyClaimless();
            ClaimsReport();
            ClaimsOff();
        }

        // Mode = claims-short: the flights and their claims, then B56 three times for what a look round costs.
        private IEnumerator ClaimsShort()
        {
            ClaimsOn();
            ScansOn();
            yield return AirFly();
            ScanReport("airfly");
            yield return AirFlyClaimless();
            yield return Ready();
            HookLog(null);
            for (int go = 1; go <= 3; go++)
            {
                string id = "B56-" + go;
                yield return Guard(id + " lifts", Lifts(45, id, 4, 2, 8f), 180f);
                ScanReport(id);
                yield return Claimless(id);
            }
            UnhookLog();
            Check("D no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            ClaimsReport();
            ScansOff();
            ClaimsOff();
        }

        private IEnumerator ClaimsRun()
        {
            ClaimsOn();
            ScansOn();
            if (!_skip.Value.Split(',').Select(s => s.Trim()).Contains("airfly"))
            {
                yield return AirFly();
                ScanReport("airfly");
                yield return AirFlyClaimless();
            }
            yield return Ready();
            HookLog(null);

            yield return Guard("B56 lifts", Lifts(45, "B56", 4, 2, 8f), 180f);
            ScanReport("B56");
            yield return Claimless("B56");

            int players = _playerClaims, falling = _playerFalling;
            yield return Guard("B14 on the path", OneThrow(), 200f);
            yield return PlayerDone();
            Check("CL B14 the player's claim ends at the throw, while the fall is still held back",
                  _playerClaims > players && _playerFalling > falling, $"{_playerClaims - players} claims, {_playerFalling - falling} ended while falling");
            yield return Claimless("B14");

            players = _playerClaims;
            _drivenClaims = _drivenAloft = _seatedClaims = 0;
            yield return Guard("B80 a driver who stops", StoppedDriver(), 200f);
            yield return DrivenDone();
            Check("CL B80 the car is claimed and its driver isn't, and the claim ends at the throw",
                  _drivenClaims > 0 && _drivenAloft > 0 && _seatedClaims == 0,
                  $"car claimed {_drivenClaims}, released still falling {_drivenAloft}, player claims {_playerClaims - players}, of them seated {_seatedClaims}");
            yield return Claimless("B80");

            // Loose things in the street may be taken meanwhile: it is the player who must not be.
            players = _playerClaims;
            yield return Guard("B18 no knockout", KnockoutBlocked(), 90f);
            yield return PlayerDone();
            yield return Guard("B18 no knockout rule, from afar", RuleFromAfar(), 120f);
            yield return PlayerDone();
            Check("CL B18 no knockout: the player is never claimed", _playerClaims == players, $"{_playerClaims - players} claims");
            yield return Claimless("B18");

            players = _playerClaims;
            yield return Guard("B81 mod off in the air", ModOffAloft(), 150f);
            yield return PlayerDone();
            Check("CL B81 the player was claimed in the air", _playerClaims > players, $"{_playerClaims - players} claims");
            yield return Claimless("B81");

            yield return Guard("B61 ways out", WaysOut(), 420f);
            yield return Claimless("B61");

            yield return Guard("CL6 another mod's claim", ClaimedByAnother(), 180f);
            DisposeOurs();
            yield return PlayerDone();
            yield return Claimless("CL6");

            yield return Guard("CL7 gone in the air", GoneInTheAir(), 180f);
            ObjectCatch.TestMove = null;
            Engine.End();
            CleanSpawned();
            yield return Claimless("CL7");

            yield return Guard("CL8 all at once", EndedInTheAir(), 180f);
            Engine.End();
            CleanSpawned();
            yield return Claimless("CL8");

            UnhookLog();
            Check("D no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            ClaimsReport();
            ScansOff();
            ClaimsOff();
        }

        // B14's first throw only: the second is for pictures from the player's own view.
        private IEnumerator OneThrow()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return PathRun(spot, "players-out", true);
        }

        // Two barrels and the player on the path; the self-test claims one barrel and the player.
        private IEnumerator ClaimedByAnother()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 45, 16, 8f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            var barrels = new List<Tracked>();
            yield return Spawn(Barrel, OnGround(meets + new Vector3(6f, 0, 0), 1f), barrels, "claimed barrel");
            yield return Spawn(Barrel, OnGround(meets + new Vector3(-6f, 0, 0), 1f), barrels, "free barrel");
            if (barrels.Count < 2) yield break;
            yield return Settle(barrels);
            uint id = IdOfPlayer(0);
            var player = Net.LocalPlayers.FirstOrDefault(p => p.NetworkId == id);
            var body = barrels[0].Now.GetComponentsInChildren<Rigidbody>().Where(b => !b.isKinematic).OrderByDescending(b => b.mass).First();
            _ours.Add(ModPhysics.Claim(this, body, "self-test"));
            _ours.Add(ModPhysics.Claim(this, player, "self-test"));
            Check("CL6 the self-test's claims open", _ours.All(c => c.Open), string.Join("; ", _ours));
            var from = Hip();
            var seen = new Touched();
            bool named = false;
            Engine.Start(plan, _lead);
            yield return Watching(35f, () =>
            {
                foreach (var one in barrels) one.Look();
                seen.Look(id, 0, from);
                named |= Candidates.Refused.Keys.Any(k => k.StartsWith("Claimed by " + OurName));
            });
            Check("CL6 the claimed barrel isn't taken", !barrels[0].Held, $"held {barrels[0].Held}");
            Check("CL6 the claimed player isn't taken or pushed", seen.Lifts == 0 && seen.Pushes == 0, seen.ToString());
            Check("CL6 the claimed barrel hardly moves (debris can hit it)", barrels[0].Moved < 2f, $"moved {barrels[0].Moved:F1} m");
            Check("CL6 the claimed player hardly moves (debris can hit them)", seen.Moved < 1.5f, seen.ToString());
            Check("CL6 the other barrel lifts", barrels[1].Lifted, $"held {barrels[1].Held}");
            Check("CL6 the refusal names the other mod", named, string.Join(", ", Candidates.Refused.Keys));
            Engine.End();
            DisposeOurs();
            yield return Wait(2f);
            Engine.Start(plan, _lead);
            yield return Watching(35f, () => barrels[0].Look(), () => barrels[0].Lifted);
            Check("CL6 once the claim is gone a tornado takes the barrel", barrels[0].Lifted, $"held {barrels[0].Held}");
            Engine.End();
            CleanSpawned();
        }

        // A tornado on the path of five barrels and two cars, with the player well off it.
        private IEnumerator InTheAir(string id, List<Tracked> all)
        {
            yield return Teleport(City);
            if (!AimOpen(id, Character().GetPlayerPosition(), 45, 4242, 12, PlaceSpots, out var plan, out var meets)) yield break;
            var cars = new List<Tracked>();
            yield return Place(all, cars, meets);
            all.AddRange(cars);
            yield return Teleport(meets + new Vector3(0, 2f, 75f));
            yield return Settle(all);
            Engine.Start(plan, _lead);
        }

        private static List<ObjectCatch.Held> ClaimedThings() =>
            ObjectCatch.Entries.Values.Where(h => h.Lifted && !h.Vehicle && h.Main && h.Owner && h.Claim != null && h.Claim.Open).ToList();

        private static List<ObjectCatch.Held> Among(List<Tracked> spawned) =>
            ClaimedThings().Where(h => spawned.Any(t => t.Now == h.Owner.gameObject)).ToList();

        private IEnumerator GoneInTheAir()
        {
            var all = new List<Tracked>();
            yield return InTheAir("CL7", all);
            var up = new Outcome();
            yield return Until(() => Among(all).Count >= 3, 40f, up);
            Check("CL7 three barrels are in the air", up.Ok, $"{Among(all).Count}");
            if (!up.Ok) yield break;
            var three = Among(all).Take(3).ToList();
            var claims = three.Select(h => h.Claim).ToList();
            var names = new[] { "switched off", "destroyed", "throwing" };
            var off = three[0].Owner.gameObject;
            var thrower = three[2];
            off.SetActive(false);
            Despawn(three[1].Owner.gameObject);
            // Named so that the log check knows this error line for one that was asked for.
            bool asked = false;
            ObjectCatch.TestMove = held =>
            {
                if (held != thrower) return;
                ObjectCatch.TestMove = null;
                asked = true;
                throw new AskedFault();
            };
            var steps = new int[3];
            var closed = new bool[3];
            var step = new WaitForFixedUpdate();
            for (int n = 0; n < 60 && closed.Contains(false); n++)
            {
                yield return step;
                for (int i = 0; i < 3; i++)
                {
                    // The destroyed one counts from when the game has really taken it away.
                    if (closed[i] || (i == 1 && three[i].Owner)) continue;
                    steps[i]++;
                    closed[i] = !claims[i].Open && three[i].Claim == null;
                }
            }
            Check("CL7 the fault was raised", asked);
            for (int i = 0; i < 3; i++)
                Check($"CL7 the claim on the one {names[i]} is gone within 3 steps", closed[i] && steps[i] <= 3, $"closed {closed[i]}, {steps[i]} steps");
            yield return Wait(2f);
            Check("CL7 the tornado goes on", Engine.Phase == EnginePhase.Running && Engine.Vortexes.Count > 0, Engine.Phase.ToString());
            if (off) off.SetActive(true);
        }

        private sealed class AskedFault : Exception
        {
            public override string ToString() => "test fault in claims CL7";
        }

        private IEnumerator EndedInTheAir()
        {
            var all = new List<Tracked>();
            yield return InTheAir("CL8", all);
            var up = new Outcome();
            yield return Until(() => ClaimedThings().Count >= 1, 40f, up);
            Check("CL8 something is in the air", up.Ok, $"{Claims.Count} claims");
            int had = Claims.Count;
            Engine.End();
            Check("CL8 no claim left in the same call as the end", had > 0 && Claims.Count == 0 && Claims.Forgotten == 0 && _claimed.Count == 0,
                  $"{had} before, {Claims.Count} after, closed by the net {Claims.Forgotten}, not released {_claimed.Count}");
        }
    }
}
