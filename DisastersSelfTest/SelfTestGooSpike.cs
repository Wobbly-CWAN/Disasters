// The goo leak's one spike (part "goospike", plan-goo.md 2.2): what cleans goo and how (K), then the chimneys, the glow, the
// arc, the splat, our own tint, a green car, a spinning car and the alarm (A to G, I). Each step ends with one
// "DATA goospike <step> yes|no <facts>" line; pictures are judged by looking at them. Test only, never in the mod.
// Steam only: Game Pass strips the particle modules it reads, and a desktop run can't settle Game Pass anyway.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using HawkNetworking;
using Disasters;
using Disasters.Weather;
using FMOD;
using FMODUnity;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    internal sealed class GooHitProbe : MonoBehaviour
    {
        internal static int Calls, WithHose, WithWater;
        internal static string Other = "", Holder = "", Water = "";

        internal static void Clear()
        {
            Calls = WithHose = WithWater = 0;
            Other = Holder = Water = "";
        }

        private void OnParticleCollision(GameObject other)
        {
            Calls++;
            Other = other.name;
            var hose = other.GetComponentInParent<FireTruckHose>();
            if (hose)
            {
                WithHose++;
                var who = hose.GetLastGrabber();
                Holder = who ? who.name : "nobody";
            }
            foreach (var one in other.GetComponentsInParent<MonoBehaviour>(true))
            {
                var water = ModInterop.As<IWaterDamage>(one);
                if (water == null) continue;
                WithWater++;
                Water = $"actual={water.IsActualWater()} burning={water.GetBurningDamage():F2}";
                break;
            }
        }
    }

    public partial class SelfTest
    {
        private static readonly Vector3 GooFire = new Vector3(-49f, 57f, -232f), GooGate = new Vector3(-736f, 74f, -161f),
            GooDocks = new Vector3(-824f, 16f, -437f), GooMuseum = new Vector3(-633f, 79f, -274f),
            GooStack = new Vector3(-790.2f, 148.4f, -232.2f), GooPlantAt = new Vector3(-760f, 100f, -290f);
        private static readonly Color GooGreen = new Color(0.25f, 0.95f, 0.15f), GooTint = new Color(0.105f, 1f, 0f);

        private readonly List<Object> _gooMade = new List<Object>();
        private readonly HashSet<string> _gooSaid = new HashSet<string>();
        private Material _gooMaterial;
        private Vector3 _gooRoad, _gooRoadWay;
        private int _gooLayer = -1;
        private PlayerVehicle _gooCar;

        private void GooData(string step, bool yes, string facts)
        {
            _gooSaid.Add(step);
            Info($"DATA goospike {step} {(yes ? "yes" : "no")} {facts}");
        }

        private void GooSkip(string step, string why)
        {
            _gooSaid.Add(step);
            Skip("goospike " + step, why);
            Info($"DATA goospike {step} skipped {why}");
        }

        private IEnumerator GooStep(string step, IEnumerator run, float limit)
        {
            yield return Guard("goospike " + step, run, limit);
            Unpin();
            KeysOf(0).Jump = false;
            if (!_gooSaid.Contains(step)) GooData(step, false, "the step did not finish (see the log)");
        }

        private IEnumerator GooSpikeSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goospike the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            PatchGroup patch = null;
            _gooSaid.Clear();
            HookLog(null);
            try
            {
                patch = ModPatches.Group(this, "test goo keys " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                    postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check("goospike the input patch applies", patch.Active, patch.Error);
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                _gooMaterial = GooMaterial(out var copied);
                Info($"DATA goospike material copied from '{copied}'");

                yield return Teleport(GooFire);
                if (GooFindRoad(GooFire, out _gooRoad, out _gooRoadWay))
                    Info($"DATA goospike road at {_gooRoad} heading {_gooRoadWay}");
                else
                {
                    _gooRoad = OnGround(GooFire);
                    _gooRoadWay = Vector3.forward;
                    Info($"DATA goospike road not found, using {_gooRoad}");
                }

                yield return GooStep("K1", GooTools(), 30f);
                yield return GooStep("K2", GooHold(), 40f);
                yield return GooStep("K3", GooHoseHits(), 60f);
                yield return Guard("goospike release", GooRelease(), 10f);
                yield return GooStep("K4", GooExtinguisher(), 80f);
                yield return Guard("goospike release", GooRelease(), 10f);
                yield return GooStep("K5", GooJumps(), 60f);
                yield return GooStep("K6", GooBar(), 40f);
                yield return GooStep("K7", GooOurEngine(), 90f);
                yield return Guard("goospike release", GooRelease(), 10f);
                yield return GooStep("A", GooChimneys(), 70f);
                yield return GooStep("B", GooGlow(), 60f);
                yield return GooStep("C", GooArcs(), 100f);
                yield return GooStep("D", GooSplat(), 80f);
                yield return GooStep("E", GooOwnTint(), 30f);
                yield return GooStep("F", GooGreenCar(), 60f);
                yield return GooStep("G", GooSpin(), 60f);
                yield return GooStep("I", GooAlarmStep(), 90f);
                Check("goospike no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                foreach (var keys in ClimbKeys.Values) { keys.Stick = 0; keys.Jump = keys.Grab = keys.OneHand = false; }
                patch?.Harmony.UnpatchSelf();
                foreach (var made in _gooMade) if (made) Object.Destroy(made);
                _gooMade.Clear();
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        // ------------------------------------------------------------------ helpers

        private static void GooPlace(Vector3 at, float heading)
        {
            var character = Character();
            character.SetPlayerPositionAndRotation(at, Quaternion.Euler(0f, heading, 0f), true);
            KeysOf(0).Heading = heading;
        }

        private static float GooHeading(Vector3 way) => Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;

        private static Vector3 GooHit(Vector3 at)
        {
            if (Physics.Raycast(new Vector3(at.x, 600f, at.z), Vector3.down, out var hit, 700f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                return hit.point;
            return OnGround(at);
        }

        // A straight, flat and empty 30 m of ground near a place, not on a roof.
        private static bool GooFindRoad(Vector3 near, out Vector3 start, out Vector3 way)
        {
            for (float r = 0f; r <= 220f; r += 10f)
                for (int a = 0; a < 360; a += 30)
                {
                    var centre = near + Quaternion.Euler(0f, a, 0f) * Vector3.forward * r;
                    for (int h = 0; h < 360; h += 45)
                    {
                        way = Quaternion.Euler(0f, h, 0f) * Vector3.forward;
                        float last = float.NaN;
                        bool good = true;
                        for (float d = 0f; d <= 30f && good; d += 3f)
                        {
                            var at = centre + way * d;
                            if (!Disasters.Ground.Terrain(at.x, at.z, out var ground) ||
                                !Physics.Raycast(new Vector3(at.x, (float)ground + 40f, at.z), Vector3.down, out var hit, 45f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                            { good = false; break; }
                            good = hit.normal.y > 0.99f && hit.point.y - ground < 2.0 && (float.IsNaN(last) || Mathf.Abs(hit.point.y - last) < 0.3f)
                                   && !Physics.CheckBox(hit.point + Vector3.up * 1.6f, new Vector3(1.8f, 1.2f, 1.8f), Quaternion.identity,
                                                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                            last = hit.point.y;
                            if (d == 0f) centre.y = hit.point.y;
                        }
                        if (good) { start = centre; return true; }
                    }
                    if (r == 0f) break;
                }
            start = default;
            way = default;
            return false;
        }

        private static string GooPath(Transform t)
        {
            var path = t.name;
            for (var p = t.parent; p; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        // A private member of a game type: a field on Steam, a property on Game Pass.
        private static object GooMember(object of, string name)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                                                       | System.Reflection.BindingFlags.NonPublic;
            var type = of.GetType();
            var field = type.GetField(name, any);
            if (field != null) return field.GetValue(of);
            return type.GetProperty(name, any)?.GetValue(of, null);
        }

        private static ParticleSystem GooSpray(Component tool, string member)
        {
            var particle = ModInterop.As<BaseParticle>(GooMember(tool, member));
            if (!particle) return null;
            return particle.GetComponentInChildren<ParticleSystem>(true);
        }

        private static string GooSprayFacts(Component tool, string member, out bool collides)
        {
            collides = false;
            var spray = GooSpray(tool, member);
            if (!spray) return "no spray";
            var particle = ModInterop.As<BaseParticle>(GooMember(tool, member));
            string water = "no IWaterDamage";
            foreach (var one in spray.GetComponentsInParent<MonoBehaviour>(true))
            {
                var found = ModInterop.As<IWaterDamage>(one);
                if (found == null) continue;
                water = $"IWaterDamage={one.GetType().Name} on '{one.name}' actual={found.IsActualWater()} burning={found.GetBurningDamage():F2}";
                break;
            }
            var systems = particle.GetComponentsInChildren<ParticleSystem>(true);
            var each = new List<string>();
            foreach (var system in systems)
            {
                var hit = system.collision;
                var main = system.main;
                collides |= hit.enabled && hit.sendCollisionMessages;
                each.Add($"'{system.name}' collision={hit.enabled} type={hit.type} with={GooLayers(hit.collidesWith.value)} messages={hit.sendCollisionMessages} " +
                         $"speed={main.startSpeed.constantMin:F1}-{main.startSpeed.constantMax:F1} life={main.startLifetime.constantMin:F2}-{main.startLifetime.constantMax:F2}");
            }
            return $"spray '{GooPath(particle.transform)}' child={particle.transform.IsChildOf(tool.transform)} {water}; {string.Join("; ", each)}";
        }

        private static string GooLayers(int mask) =>
            string.Join(",", Enumerable.Range(0, 32).Where(l => (mask & (1 << l)) != 0).Select(l => $"{l}:{LayerMask.LayerToName(l)}"));

        private static bool GooOriginal(Component tool)
        {
            var dynamic = tool.GetComponentInParent<WorldDynamicObject>();
            return dynamic && dynamic.IsOrignalObject();
        }

        private static T GooNearest<T>(IEnumerable<T> all) where T : Component
        {
            var from = Character().GetPlayerPosition();
            return all.Where(o => o && o.gameObject.activeInHierarchy).OrderBy(o => (o.transform.position - from).sqrMagnitude).FirstOrDefault();
        }

        private Material GooMaterial(out string copied)
        {
            var found = Resources.FindObjectsOfTypeAll<Material>()
                .FirstOrDefault(m => m && m.shader && m.shader.name == "Standard" && m.IsKeywordEnabled("_EMISSION"));
            Material material;
            if (found)
            {
                copied = found.name;
                material = new Material(found);
                foreach (var map in new[] { "_MainTex", "_EmissionMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_ParallaxMap",
                                            "_DetailMask", "_DetailAlbedoMap" })
                    if (material.HasProperty(map)) material.SetTexture(map, null);
                material.SetColor("_Color", new Color(0f, 1f, 0.05f));
                material.SetColor("_EmissionColor", new Color(0f, 2f, 0.1f));
            }
            else
            {
                copied = "none: Hidden/Internal-Colored";
                material = new Material(Shader.Find("Hidden/Internal-Colored")) { color = new Color(0f, 1f, 0.05f) };
            }
            _gooMade.Add(material);
            return material;
        }

        private GameObject GooShape(PrimitiveType type, Vector3 at, Vector3 scale)
        {
            var o = GameObject.CreatePrimitive(type);
            o.name = "DisastersSelfTest goo";
            Object.DestroyImmediate(o.GetComponent<Collider>());
            o.transform.position = at;
            o.transform.localScale = scale;
            o.GetComponent<MeshRenderer>().sharedMaterial = _gooMaterial;
            _gooMade.Add(o);
            return o;
        }

        private static IEnumerator GooFrames(float seconds, List<float> times)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                times.Add(Time.unscaledDeltaTime * 1000f);
            }
        }

        // ------------------------------------------------------------------ K1 to K4: the tools

        private IEnumerator GooTools()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var hoses = Object.FindObjectsOfType<FireTruckHose>().ToList();
            var portable = Object.FindObjectsOfType<PortableHosePipe>().ToList();
            var ext = Object.FindObjectsOfType<FireExtinguisher>().ToList();
            double find = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            int drops = Object.FindObjectsOfType<WaterParticle>().Length;
            double findDrops = clock.Elapsed.TotalMilliseconds;
            bool good = false;
            foreach (var hose in hoses)
            {
                var facts = GooSprayFacts(hose, "waterParticleSystem", out var collides);
                good |= collides;
                Info($"DATA goospike K1 hose at {hose.transform.position} '{GooPath(hose.transform)}' original={GooOriginal(hose)} {facts}");
                yield return null;
            }
            foreach (var pipe in portable)
            {
                var hose = ModInterop.As<FireTruckHose>(GooMember(pipe, "hose"));
                Info($"DATA goospike K1 portable at {pipe.transform.position} '{GooPath(pipe.transform)}' original={GooOriginal(pipe)} hose={(hose ? GooPath(hose.transform) : "none")}");
            }
            foreach (var one in ext)
                Info($"DATA goospike K1 extinguisher at {one.transform.position} '{GooPath(one.transform)}' original={GooOriginal(one)} {GooSprayFacts(one, "ps_Extinguisher", out _)}");
            GooData("K1", good, $"hoses={hoses.Count} portable={portable.Count} extinguishers={ext.Count} waterParticles={drops} " +
                                $"findTools={find:F1} ms findDrops={findDrops:F1} ms hoseSprayCollidesAndSends={good}");
        }

        private FireTruckHose _gooHose;
        private bool _gooHolding;

        private IEnumerator GooHold()
        {
            var hose = GooNearest(Object.FindObjectsOfType<FireTruckHose>().Where(h => !h.GetComponentInParent<PortableHosePipe>()))
                       ?? GooNearest(Object.FindObjectsOfType<FireTruckHose>());
            if (!hose) { GooSkip("K2", "no hose loaded"); yield break; }
            var owner = hose.GetComponentInParent<PlayerVehicle>();
            var body = owner ? owner.transform : hose.transform.root;
            var out_ = Vector3.ProjectOnPlane(hose.transform.position - body.position, Vector3.up);
            if (out_.sqrMagnitude < 0.5f) out_ = hose.transform.forward;
            out_ = Vector3.ProjectOnPlane(out_, Vector3.up).normalized;
            var stand = GooHit(hose.transform.position + out_ * 1.5f);
            if (stand.y > hose.transform.position.y + 1f) stand = hose.transform.position + out_ * 1.5f;
            GooPlace(stand + Vector3.up * 0.5f, GooHeading(out_));
            yield return Wait(3f);
            int id = hose.GetInstanceID();
            var hand = Character().GetPlayerBody().GetLeftHand();
            hand.ForceGrab(hose.gameObject, null, true);
            var keys = KeysOf(0);
            keys.OneHand = keys.Grab = true;
            yield return Wait(1.5f);
            var held = Object.FindObjectsOfType<FireTruckHose>().FirstOrDefault(h => h.IsPlayersGrabbing());
            if (held)
            {
                _gooHose = held;
                _gooHolding = true;
                var spray = GooSpray(held, "waterParticleSystem");
                var who = held.GetLastGrabber();
                GooData("K2", spray && spray.isPlaying && who == Character(),
                        $"held=yes sameObject={held.GetInstanceID() == id} water={spray && spray.isPlaying} grabberIsPlayer={who == Character()} at {held.transform.position}");
            }
            else
            {
                _gooHose = GooNearest(Object.FindObjectsOfType<FireTruckHose>());
                if (_gooHose) _gooHose.SetWaterParticleOn(true);
                yield return Wait(1f);
                var spray = _gooHose ? GooSpray(_gooHose, "waterParticleSystem") : null;
                GooData("K2", false, $"held=no handHolds={hand.GetGrabbingObject()} turnedOnByCall water={spray && spray.isPlaying}");
            }
        }

        private IEnumerator GooHoseHits()
        {
            var spray = _gooHose ? GooSpray(_gooHose, "waterParticleSystem") : null;
            if (!spray) { GooSkip("K3", "no hose with a spray"); yield break; }
            int mask = 0;
            foreach (var system in ModInterop.As<BaseParticle>(GooMember(_gooHose, "waterParticleSystem")).GetComponentsInChildren<ParticleSystem>(true))
                if (system.collision.enabled && system.collision.sendCollisionMessages) { mask |= system.collision.collidesWith.value; spray = system; }
            if (mask == 0) { GooSkip("K3", "the spray sends no collision messages"); yield break; }
            int hip = Character().GetHipRigidbody().gameObject.layer;
            var car = GooNearest(Object.FindObjectsOfType<PlayerVehicle>());
            var carCollider = car ? car.GetComponentsInChildren<Collider>().FirstOrDefault(c => !c.isTrigger) : null;
            int carLayer = carCollider ? carCollider.gameObject.layer : 0;
            Func<int, bool> passes = l => Physics.GetIgnoreLayerCollision(l, hip) && Physics.GetIgnoreLayerCollision(l, carLayer);
            var layers = Enumerable.Range(0, 32).Where(l => (mask & (1 << l)) != 0).OrderBy(l => passes(l) ? 0 : 1).Take(4).ToList();
            Info($"DATA goospike K3 mask={GooLayers(mask)} playerLayer={hip} carLayer={carLayer} tried={string.Join(",", layers.Select(l => $"{l}(passes={passes(l)})"))}");
            bool yes = false;
            var all = new List<string>();
            bool pictured = false;
            foreach (int layer in layers)
            {
                var forward = spray.transform.forward;
                var centre = GooHit(spray.transform.position + forward * 5f);
                if (Physics.Raycast(spray.transform.position + forward * 5f + Vector3.up * 3f, Vector3.down, out var below, 30f,
                                    Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) centre = below.point;
                centre += Vector3.down * 0.3f;
                var o = new GameObject("DisastersSelfTest goo probe");
                _gooMade.Add(o);
                o.layer = layer;
                o.transform.position = centre;
                o.AddComponent<SphereCollider>().radius = 1.5f;
                var probe = ModInterop.AddComponent<GooHitProbe>(o);
                var mark = GooShape(PrimitiveType.Sphere, centre, Vector3.one * 3f);
                GooHitProbe.Clear();
                yield return Wait(3f);
                string line = $"layer {layer} passes={passes(layer)} calls={GooHitProbe.Calls} other='{GooHitProbe.Other}' hoseFound={GooHitProbe.WithHose} " +
                              $"holder={GooHitProbe.Holder} water={GooHitProbe.WithWater} {GooHitProbe.Water} probeThere={probe != null}";
                Info($"DATA goospike K3 {line} centre={centre} sprayAt={spray.transform.position} forward={forward}");
                all.Add($"{layer}:{GooHitProbe.Calls}{(passes(layer) ? "p" : "")}");
                if (GooHitProbe.Calls >= 10 && (_gooLayer < 0 || passes(layer) && !yes)) _gooLayer = layer;
                yes |= passes(layer) && GooHitProbe.Calls >= 10 && GooHitProbe.WithHose > 0 && GooHitProbe.Holder != "nobody";
                if (!pictured)
                {
                    pictured = true;
                    var side = Vector3.Cross(Vector3.up, forward).normalized;
                    var middle = Vector3.Lerp(spray.transform.position, centre, 0.5f);
                    yield return Pin(middle + side * 9f + Vector3.up * 4f, middle);
                    yield return Shot("K-hose");
                    Unpin();
                }
                Object.Destroy(o);
                Object.Destroy(mark);
                yield return null;
            }
            if (_gooLayer < 0 && layers.Count > 0) _gooLayer = layers[0];
            GooData("K3", yes, $"calls by layer (p = passes players and cars) {string.Join(" ", all)}; layer kept={_gooLayer}");
        }

        // Lets go of what either hand holds and turns a hose turned on by the test off.
        private IEnumerator GooRelease()
        {
            var keys = KeysOf(0);
            keys.Grab = keys.OneHand = false;
            var bodyOf = Character().GetPlayerBody();
            foreach (var hand in new[] { bodyOf.GetLeftHand(), bodyOf.GetRightHand() })
                if (hand.GetGrabbingObject()) hand.ForceUngrab();
            if (_gooHose && !_gooHolding) _gooHose.SetWaterParticleOn(false);
            _gooHolding = false;
            yield return Wait(1f);
        }

        private IEnumerator GooExtinguisher()
        {
            var ext = GooNearest(Object.FindObjectsOfType<FireExtinguisher>());
            if (!ext)
            {
                yield return Teleport(new Vector3(-12f, 41f, -390f));
                ext = GooNearest(Object.FindObjectsOfType<FireExtinguisher>());
            }
            if (!ext) { GooSkip("K4", "no extinguisher loaded"); yield break; }
            GooPlace(ext.transform.position + new Vector3(1f, 0.3f, 0f), GooHeading(Vector3.left));
            yield return Wait(3f);
            var hand = Character().GetPlayerBody().GetRightHand();
            var keys = KeysOf(0);
            float before = Character().GetHipRigidbody().position.y;
            hand.ForceGrab(ext.gameObject, null, true);
            keys.Grab = true;
            yield return Wait(1.5f);
            if (!hand.GetGrabbingObject())
            {
                // The game swaps a scene's own extinguisher for a networked one, which the hand doesn't take over.
                ext = GooNearest(Object.FindObjectsOfType<FireExtinguisher>().Where(e => !GooOriginal(e)));
                if (ext) hand.ForceGrab(ext.gameObject, null, true);
                yield return Wait(1f);
            }
            var held = Object.FindObjectsOfType<FireExtinguisher>().FirstOrDefault(e => e.enabled);
            if (!held) { GooSkip("K4", $"the extinguisher couldn't be held (hand holds {hand.GetGrabbingObject()})"); yield break; }
            var spray = GooSpray(held, "ps_Extinguisher");
            if (!spray) { GooSkip("K4", "the extinguisher has no spray"); yield break; }
            var forward = spray.transform.forward;
            var centre = spray.transform.position + forward * 3f;
            if (Physics.Raycast(centre + Vector3.up * 3f, Vector3.down, out var below, 30f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                centre = below.point;
            centre += Vector3.down * 0.3f;
            var o = new GameObject("DisastersSelfTest goo probe");
            _gooMade.Add(o);
            var system = spray.collision;
            o.layer = _gooLayer >= 0 ? _gooLayer : Enumerable.Range(0, 32).FirstOrDefault(l => (system.collidesWith.value & (1 << l)) != 0);
            o.transform.position = centre;
            o.AddComponent<SphereCollider>().radius = 1.5f;
            ModInterop.AddComponent<GooHitProbe>(o);
            var mark = GooShape(PrimitiveType.Sphere, centre, Vector3.one * 3f);
            GooHitProbe.Clear();
            yield return Wait(3f);
            float after = Character().GetHipRigidbody().position.y;
            var facts = GooSprayFacts(held, "ps_Extinguisher", out _);
            var side = Vector3.Cross(Vector3.up, forward).normalized;
            var middle = Vector3.Lerp(spray.transform.position, centre, 0.5f);
            yield return Pin(middle + side * 7f + Vector3.up * 3f, middle);
            yield return Shot("K-ext");
            Unpin();
            Info($"DATA goospike K4 {facts}");
            GooData("K4", GooHitProbe.Calls >= 10 && GooHitProbe.WithWater > 0,
                    $"calls={GooHitProbe.Calls} layer={o.layer} waterDamage={GooHitProbe.WithWater} {GooHitProbe.Water} enabled={held.enabled} hipY {before:F2} to {after:F2}");
            Object.Destroy(o);
            Object.Destroy(mark);
        }

        // ------------------------------------------------------------------ K5: jumping

        private IEnumerator GooJumps()
        {
            GooPlace(_gooRoad + _gooRoadWay * 6f + Vector3.up * 1.2f, GooHeading(_gooRoadWay));
            yield return Wait(4f);
            var character = Character();
            var movement = character.GetPlayerCharacterMovement();
            var hip = character.GetHipRigidbody();
            var centre = GooHit(hip.position);
            var disc = GooShape(PrimitiveType.Cylinder, centre + Vector3.up * 0.03f, new Vector3(5f, 0.02f, 5f));
            var side = Vector3.Cross(Vector3.up, _gooRoadWay).normalized;
            yield return Pin(centre + side * 6f + Vector3.up * 2.5f, centre + Vector3.up);
            var keys = KeysOf(0);
            keys.Stick = 0;

            var landings = new List<float>();
            bool was = movement.IsGrounded(), pictured = false, inside = true;
            float began = Time.time, left = was ? -1f : Time.time, farthest = 0f;
            int ups = 0;
            while (landings.Count < 8 && Time.time - began < 25f)
            {
                bool grounded = movement.IsGrounded();
                keys.Jump = grounded;
                if (grounded != was)
                {
                    float away = Vector3.ProjectOnPlane(hip.position - centre, Vector3.up).magnitude;
                    Info($"DATA goospike K5 t={Time.time - began:F2} grounded={grounded} at {hip.position} fromCentre={away:F2}");
                    if (!grounded) { left = Time.time; ups++; }
                    else if (left >= 0f && Time.time - left >= 0.2f)
                    {
                        landings.Add(Time.time);
                        farthest = Mathf.Max(farthest, away);
                        inside &= away <= 2.5f;
                    }
                    was = grounded;
                }
                if (!pictured && !grounded && landings.Count >= 2 && Time.time - left > 0.25f)
                {
                    pictured = true;
                    StartCoroutine(Shot("K-jump"));
                }
                yield return new WaitForFixedUpdate();
            }
            keys.Jump = false;
            yield return Wait(2f);
            float mean = landings.Count > 1 ? (landings[landings.Count - 1] - landings[0]) / (landings.Count - 1) : -1f;

            var ragdoll = character.GetRagdollController();
            was = movement.IsGrounded();
            left = was ? -1f : Time.time;
            int knocked = 0;
            float at = Time.time;
            ragdoll.Knockout();
            bool isDown = ragdoll.IsKnockedout();
            while (Time.time - at < 6f)
            {
                bool grounded = movement.IsGrounded();
                if (grounded != was)
                {
                    Info($"DATA goospike K5 knockout t={Time.time - at:F2} grounded={grounded} at {hip.position}");
                    if (!grounded) left = Time.time;
                    else if (left >= 0f && Time.time - left >= 0.2f) knocked++;
                    was = grounded;
                }
                yield return new WaitForFixedUpdate();
            }
            ragdoll.Wakeup(true);
            Object.Destroy(disc);
            GooData("K5", landings.Count >= 8 && inside && mean > 0f && mean <= 1.3f,
                    $"landings={landings.Count} of 8, leftGround={ups} mean gap={mean:F2} s, farthest {farthest:F2} m from centre, knockedOut={isDown} knockoutLandings={knocked}");
            yield return Wait(2f);
        }

        // ------------------------------------------------------------------ K6: popup and bar

        private IEnumerator GooBar()
        {
            var player = PlayerAt(0);
            var canvas = LocalPc(0).GetPlayerBasedUI().GetUIGameplayCanvas().GetExternalCanvas().transform as RectTransform;
            if (!canvas) { GooSkip("K6", "no external canvas"); yield break; }
            var back = new GameObject("DisastersSelfTest goo bar", typeof(RectTransform));
            _gooMade.Add(back);
            var rect = back.GetComponent<RectTransform>();
            rect.SetParent(canvas, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -170f);
            rect.sizeDelta = new Vector2(520f, 34f);
            back.AddComponent<UnityEngine.UI.Image>().color = new Color(0.08f, 0.08f, 0.08f, 0.85f);
            var fill = new GameObject("fill", typeof(RectTransform));
            var inner = fill.GetComponent<RectTransform>();
            inner.SetParent(rect, false);
            inner.anchorMin = inner.anchorMax = inner.pivot = new Vector2(0f, 0.5f);
            inner.anchoredPosition = new Vector2(4f, 0f);
            fill.AddComponent<UnityEngine.UI.Image>().color = new Color(0.2f, 0.95f, 0.15f);

            var popup = new ModNotifyOptions { Seconds = 2.5f, Color = Color.green };
            var head = new ModNotifyOptions { Seconds = 5f };
            var sent = ModNotify.Show(this, player, ModNotifyPlace.Feed, "+4% cleaned up", popup);
            foreach (int percent in new[] { 0, 37, 62, 100 })
            {
                inner.sizeDelta = new Vector2(512f * percent / 100f, 26f);
                ModNotify.Show(this, player, ModNotifyPlace.UpperCenter, "Cleanup progress", head);
                ModNotify.Show(this, player, ModNotifyPlace.Feed, "+4% cleaned up", popup);
                yield return Wait(1f);
                yield return Shot($"K-bar-{percent:00}");
            }
            Object.Destroy(back);
            ModNotify.Clear(this, player, ModNotifyPlace.Feed);
            ModNotify.Show(this, player, ModNotifyPlace.UpperCenter, "Cleanup progress [######----] 62%", head);
            ModNotify.Show(this, player, ModNotifyPlace.Center, "Cleanup progress ▮▮▮▮▮▮▯▯▯▯ 62%", head);
            yield return Wait(1f);
            yield return Shot("J-bar");
            ModNotify.Clear(this, player, ModNotifyPlace.UpperCenter);
            ModNotify.Clear(this, player, ModNotifyPlace.Center);
            GooData("K6", sent == ModSendResult.RanHere, $"popup result={sent}, canvas {canvas.rect.width:F0}x{canvas.rect.height:F0} units; the look is judged from K-bar and J-bar");
        }

        // ------------------------------------------------------------------ K7: a green fire engine of ours

        private static void GooPaint(IEnumerable<MeshRenderer> renderers)
        {
            foreach (var r in renderers)
            {
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                block.SetColor("_Color", GooTint);
                block.SetColor("_ReplaceColor", GooTint);
                r.SetPropertyBlock(block);
            }
        }

        private IEnumerator GooOurEngine()
        {
            // The city's engine: the one nearest the fire station. Its own asset address spawns the copy.
            GooPlace(_gooRoad + Vector3.up * 1.2f, GooHeading(_gooRoadWay));
            yield return Wait(8f);
            var here = Character().GetPlayerPosition();
            var source = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && v.GetComponentInChildren<FireTruckHose>())
                .OrderBy(v => (v.transform.position - GooFire).sqrMagnitude).FirstOrDefault();
            var reference = source ? HawkNetworkManager.DefaultInstance.GetNetworkAssetReference(source.GetAssetId()) : null;
            if (reference == null) { GooSkip("K7", "no fire engine to take the address from"); yield break; }
            Info($"DATA goospike K7 engine '{source.name}' address={reference.AssetGUID}");

            var at = GooHit(_gooRoad + _gooRoadWay * 12f) + Vector3.up * 1.5f;
            var made = new List<Tracked>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            yield return Spawn(reference.AssetGUID, at, made, "goo fire engine", asSceneObject: false);
            double ms = clock.Elapsed.TotalMilliseconds;
            if (made.Count == 0) { GooData("K7", false, $"no spawn after {ms:F0} ms"); yield break; }
            var engine = made[0].Original;
            yield return Wait(3f);
            var renderers = engine.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToList();
            Info($"DATA goospike K7 renderers={renderers.Count} shaders {string.Join(", ", renderers.SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => m.shader.name).Distinct())}");
            var hoses = engine.GetComponentsInChildren<FireTruckHose>(true);
            var dynamic = engine.GetComponent<WorldDynamicObject>();
            bool original = dynamic && dynamic.IsOrignalObject();
            foreach (var h in hoses) Info($"DATA goospike K7 hose '{GooPath(h.transform)}' {GooSprayFacts(h, "waterParticleSystem", out _)}");
            GooPaint(renderers);
            var middle = engine.transform.position + Vector3.up;
            var side = Vector3.Cross(Vector3.up, _gooRoadWay).normalized;
            yield return Pin(middle + side * 9f - _gooRoadWay * 5f + Vector3.up * 3f, middle);
            yield return Wait(1f);
            yield return Shot("K7-green-truck");
            Unpin();

            // K2 and K3 with this engine's hose, on K3's layer.
            var hose = hoses.FirstOrDefault(h => h.gameObject.activeInHierarchy);
            bool held = false;
            int calls = 0, found = 0;
            if (hose)
            {
                var out_ = Vector3.ProjectOnPlane(hose.transform.position - engine.transform.position, Vector3.up);
                if (out_.sqrMagnitude < 0.5f) out_ = -_gooRoadWay;
                out_.Normalize();
                GooPlace(GooHit(hose.transform.position + out_ * 1.5f) + Vector3.up * 0.5f, GooHeading(out_));
                yield return Wait(3f);
                var hand = Character().GetPlayerBody().GetLeftHand();
                hand.ForceGrab(hose.gameObject, null, true);
                var keys = KeysOf(0);
                keys.OneHand = keys.Grab = true;
                yield return Wait(1.5f);
                held = hose.IsPlayersGrabbing();
                if (!held) hose.SetWaterParticleOn(true);
                _gooHose = hose;
                _gooHolding = held;
                yield return Wait(0.5f);
                var particle = ModInterop.As<BaseParticle>(GooMember(hose, "waterParticleSystem"));
                var spray = particle ? particle.GetComponentsInChildren<ParticleSystem>(true)
                    .FirstOrDefault(p => p.collision.enabled && p.collision.sendCollisionMessages) : null;
                if (spray)
                {
                    var forward = spray.transform.forward;
                    var centre = spray.transform.position + forward * 5f;
                    if (Physics.Raycast(centre + Vector3.up * 3f, Vector3.down, out var below, 30f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                        centre = below.point;
                    centre += Vector3.down * 0.3f;
                    var o = new GameObject("DisastersSelfTest goo probe");
                    _gooMade.Add(o);
                    var hit = spray.collision;
                    o.layer = _gooLayer >= 0 ? _gooLayer : Enumerable.Range(0, 32).FirstOrDefault(l => (hit.collidesWith.value & (1 << l)) != 0);
                    o.transform.position = centre;
                    o.AddComponent<SphereCollider>().radius = 1.5f;
                    ModInterop.AddComponent<GooHitProbe>(o);
                    var mark = GooShape(PrimitiveType.Sphere, centre, Vector3.one * 3f);
                    GooHitProbe.Clear();
                    yield return Wait(3f);
                    calls = GooHitProbe.Calls;
                    found = GooHitProbe.WithHose;
                    Info($"DATA goospike K7 layer {o.layer} calls={calls} other='{GooHitProbe.Other}' hoseFound={found} holder={GooHitProbe.Holder} water={GooHitProbe.WithWater} {GooHitProbe.Water}");
                    var across = Vector3.Cross(Vector3.up, forward).normalized;
                    var between = Vector3.Lerp(spray.transform.position, centre, 0.5f);
                    yield return Pin(between + across * 9f + Vector3.up * 4f, between);
                    yield return Shot("K7-hose");
                    Unpin();
                    Object.Destroy(o);
                    Object.Destroy(mark);
                }
                yield return GooRelease();
            }
            _gooHose = null;
            CleanSpawned();
            yield return Wait(3f);
            bool gone = !engine || !engine.activeInHierarchy;
            GooData("K7", calls >= 10 && gone,
                    $"spawn {ms:F0} ms, original={original}, hoses={hoses.Length}, held={held}, hits {calls / 3f:F1} a second, hoseFound={found}, gone={gone}; green judged from K7-green-truck");
        }

        // ------------------------------------------------------------------ A: chimneys

        private static List<ParticleSystem> GooSmoke() => Object.FindObjectsOfType<ParticleSystem>()
            .Where(p => (p.name == "Power Plant Smoke" || p.name == "Smoke02") && (p.transform.position - GooPlantAt).magnitude < 200f).ToList();

        private static void GooStartColor(ParticleSystem system, ParticleSystem.MinMaxGradient colour)
        {
            object main = system.main;
            main.GetType().GetProperty("startColor").SetValue(main, colour, null);
        }

        private static void GooListSmoke(string where, List<ParticleSystem> smoke)
        {
            foreach (var one in smoke)
            {
                var renderer = one.GetComponent<ParticleSystemRenderer>();
                var material = renderer ? renderer.sharedMaterial : null;
                Info($"DATA goospike A smoke from {where}: '{one.name}' at {one.transform.position} startColor={one.main.startColor.color} " +
                     $"material={(material ? material.name : "none")} shader={(material ? material.shader.name : "none")} playing={one.isPlaying}");
            }
        }

        private IEnumerator GooChimneys()
        {
            yield return Teleport(GooGate);
            var smoke = GooSmoke();
            GooListSmoke("the gate", smoke);
            var table = new[] { new Vector3(-802f, 145.5f, -328.3f), new Vector3(-727f, 145.4f, -328.6f), GooStack,
                                new Vector3(-727.9f, 107.6f, -290.8f), new Vector3(-742.6f, 107.6f, -290.8f), new Vector3(-756.8f, 107.6f, -290.8f) };
            var chimneys = Object.FindObjectsOfType<MeshRenderer>()
                .Where(r => (r.name.StartsWith("ChimneyStack") || r.name.StartsWith("Env_Nuclear_Smokestack") || r.name.StartsWith("Env_SmokeStack"))
                            && (r.bounds.center - GooPlantAt).magnitude < 200f).ToList();
            foreach (var r in chimneys)
                Info($"DATA goospike A renderer '{r.name}' centre={r.bounds.center} size={r.bounds.size} top={r.bounds.max.y:F1}");
            int matched = 0;
            var off = new List<string>();
            for (int i = 0; i < table.Length; i++)
            {
                float under = i < 2 ? 2f : 0.5f;
                var best = chimneys.Select(r => new Vector3(r.bounds.center.x, r.bounds.max.y - under, r.bounds.center.z))
                    .OrderBy(m => (m - table[i]).sqrMagnitude).Cast<Vector3?>().FirstOrDefault();
                float away = best.HasValue ? (best.Value - table[i]).magnitude : 999f;
                if (away <= 3f) matched++;
                off.Add($"{away:F1}");
            }
            var before = smoke.Select(p => (System: p, Colour: p.main.startColor)).ToList();
            foreach (var one in smoke) GooStartColor(one, new ParticleSystem.MinMaxGradient(GooGreen));
            yield return Wait(8f);
            yield return Pin(new Vector3(-700f, 120f, -200f), new Vector3(-770f, 130f, -300f));
            yield return Wait(1f);
            yield return Shot("A-plant");
            Unpin();
            yield return Teleport(GooFire);
            var city = GooSmoke();
            GooListSmoke("the fire station", city);
            foreach (var one in city.Where(p => before.All(b => b.System != p))) before.Add((one, one.main.startColor));
            foreach (var one in city) GooStartColor(one, new ParticleSystem.MinMaxGradient(GooGreen));
            yield return Wait(8f);
            var eye = Character().GetPlayerPosition() + Vector3.up * 20f;
            yield return Pin(eye, new Vector3(-760f, 130f, -290f));
            yield return Wait(1f);
            yield return Shot("A-city");
            Unpin();
            foreach (var (system, colour) in before) if (system) GooStartColor(system, colour);
            GooData("A", smoke.Count == 6 && city.Count == 6 && matched == 6,
                    $"systems at gate={smoke.Count} fire station={city.Count}; mouths within 3 m={matched} of 6 (off {string.Join("/", off)} m); green judged from A-plant");
        }

        // ------------------------------------------------------------------ B: glow

        private IEnumerator GooGlow()
        {
            GooPlace(_gooRoad + Vector3.up * 1.2f, GooHeading(_gooRoadWay));
            yield return Wait(8f);
            var feet = GooHit(Character().GetPlayerPosition());
            var side = Vector3.Cross(Vector3.up, _gooRoadWay).normalized;
            var ahead = feet + _gooRoadWay * 12f;
            var sphere = GooShape(PrimitiveType.Sphere, GooHit(ahead - side * 2.5f) + Vector3.up * 1.6f, Vector3.one * 3f);
            var disc = GooShape(PrimitiveType.Cylinder, GooHit(ahead + side * 2.5f) + Vector3.up * 0.04f, new Vector3(3f, 0.02f, 3f));
            var eye = feet - _gooRoadWay * 2f + Vector3.up * 4f;
            yield return Pin(eye, ahead);
            yield return Wait(1f);
            yield return Shot("B-day");
            yield return SetTimeAndWait(NightTime);
            yield return Wait(3f);
            yield return PinnedShot("B-night");
            yield return SetTimeAndWait(DayTime);
            Object.Destroy(sphere);
            Object.Destroy(disc);
            GooData("B", _gooMaterial && _gooMaterial.shader.name == "Standard", $"material shader={_gooMaterial.shader.name}; glow judged from B-day and B-night");
        }

        // ------------------------------------------------------------------ C: the arc

        private static Vector3 GooAt(Vector3 from, Vector3 to, float flight, float t)
        {
            // Wind 0.6 from the north.
            var wind = new Vector3(0f, 0f, -1f);
            const float strength = 0.6f, bow = 0.08f;
            float p = Mathf.Clamp01(t / flight);
            float far = Vector3.ProjectOnPlane(to - from, Vector3.up).magnitude;
            float mean = far / flight;
            float a = mean <= 30f ? 0f : Mathf.Min(0.85f, 1f - 30f / mean);
            float u = p - a * Mathf.Sin(2f * Mathf.PI * p) / (2f * Mathf.PI);
            var at = Vector3.Lerp(from, to, u) + wind * bow * strength * far * 4f * u * (1f - u);
            at.y = from.y + (to.y - from.y) * u + 4f * (40f + 0.13f * far) * u * (1f - u);
            return at;
        }

        private IEnumerator GooFly(string name, Vector3 eye, Vector3 look, Vector3 land)
        {
            float far = Vector3.ProjectOnPlane(land - GooStack, Vector3.up).magnitude;
            float flight = Mathf.Clamp(6f + far / 250f, 6f, 14f);
            var holder = new GameObject("DisastersSelfTest goo arc");
            _gooMade.Add(holder);
            var tails = new Puffs(holder.transform, "goo tail", LookAssets.Dust ?? LookAssets.Cloud, 360);
            var blobs = new GameObject[6];
            var seen = new int[6];
            var seenAtEnd = new int[6];
            yield return Pin(eye, look);
            var camera = ModCameras.All.First(c => c.IsValid).Camera;
            Info($"DATA goospike C {name} fogEnd={RenderSettings.fogEndDistance:F0} farClip={camera.farClipPlane:F0} distance={far:F0} flight={flight:F1} land={land}");
            float began = Time.time, next = 1f;
            int picture = 0;
            while (Time.time - began < 20f)
            {
                float now = Time.time - began;
                var lens = camera.transform.position;
                bool shoot = now >= next;
                var line = new List<string>();
                for (int i = 0; i < 6; i++)
                {
                    float age = now - i * 2f;
                    if (age < 0f || age > flight)
                    {
                        if (blobs[i]) Object.Destroy(blobs[i]);
                        continue;
                    }
                    if (!blobs[i]) blobs[i] = GooShape(PrimitiveType.Sphere, GooStack, Vector3.one);
                    var at = GooAt(GooStack, land, flight, age);
                    var way = GooAt(GooStack, land, flight, age + 0.05f) - at;
                    float away = Vector3.Distance(at, lens);
                    float width = Mathf.Max(3f, 0.009f * away);
                    blobs[i].transform.position = at;
                    if (way.sqrMagnitude > 0.001f) blobs[i].transform.rotation = Quaternion.LookRotation(way);
                    blobs[i].transform.localScale = new Vector3(width * 0.85f, width * 0.85f, width * 1.4f);
                    for (int k = 1; k <= 30; k++)
                    {
                        float past = age - 0.05f * k;
                        if (past < 0f) break;
                        tails.Add(GooAt(GooStack, land, flight, past), width * (1f - 0.8f * k / 30f), 0.7f * (1f - k / 30f), GooGreen, i * 40 + k * 11);
                    }
                    if (!shoot) continue;
                    var view = camera.WorldToViewportPoint(at);
                    bool visible = view.z > 0f && view.x >= 0f && view.x <= 1f && view.y >= 0f && view.y <= 1f
                                   && !Physics.Linecast(lens, at, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);
                    if (visible) seen[i]++;
                    if (visible && age > flight - 3f) seenAtEnd[i]++;
                    line.Add($"{i}:{away:F0} m{(visible ? "" : " hidden")}");
                }
                tails.Flush();
                if (shoot)
                {
                    next += 1f;
                    picture++;
                    Info($"DATA goospike C {name}-{picture:00} {string.Join(", ", line)}");
                    StartCoroutine(Shot($"{name}-{picture:00}"));
                }
                yield return null;
            }
            foreach (var blob in blobs) if (blob) Object.Destroy(blob);
            Object.Destroy(holder);
            _gooArc.Add($"{name} seen per blob {string.Join("/", seen)}, in the last 3 s {string.Join("/", seenAtEnd)}");
            _gooArcYes &= seen.All(s => s >= 6) && seenAtEnd.All(s => s >= 1);
            Unpin();
        }

        private readonly List<string> _gooArc = new List<string>();
        private bool _gooArcYes;

        private IEnumerator GooArcs()
        {
            _gooArc.Clear();
            _gooArcYes = true;
            yield return Teleport(GooFire);
            var here = Character().GetPlayerPosition();
            var front = Vector3.ProjectOnPlane(GooStack - here, Vector3.up).normalized;
            var eye = here + Vector3.up * 3f - front * 4f;
            yield return GooFly("C-city", eye, eye + front * 100f + Vector3.up * 20f, GooHit(here + front * 30f));
            yield return Teleport(GooGate);
            here = Character().GetPlayerPosition();
            front = Vector3.ProjectOnPlane(GooStack - here, Vector3.up).normalized;
            eye = here + Vector3.up * 3f - front * 8f;
            yield return GooFly("C-plant", eye, Vector3.Lerp(here + front * 30f, GooStack, 0.6f) + Vector3.up * 15f, GooHit(here + front * 30f));
            GooData("C", _gooArcYes, $"{string.Join("; ", _gooArc)} (camera view and line of sight; the pictures decide)");
        }

        // ------------------------------------------------------------------ D: splat and splash

        private IEnumerator GooSplat()
        {
            var names = new[] { "99526f99dc69b5c4b95bf92b67846ebe", "c85a0014fc68f86448dabebe5cafe7d7", "250e723afd375f94db16b43ff2b13ee6" };
            var prefabs = new BaseParticle[3];
            for (int i = 0; i < 3; i++)
            {
                var handle = Addressables.LoadAssetAsync<GameObject>(names[i]);
                var done = new Outcome();
                yield return Until(() => handle.IsDone, 30f, done);
                var prefab = done.Ok ? handle.Result : null;
                if (prefab) prefabs[i] = ModInterop.Keep(prefab).GetComponent<BaseParticle>();
                Info($"DATA goospike D prefab {names[i]} loaded={(bool)prefab} particle={(bool)prefabs[i]} name={(prefab ? prefab.name : "")}");
            }
            if (!prefabs[0] || !prefabs[2]) { GooData("D", false, "a toxic prefab did not load"); yield break; }
            var particles = UnitySingleton<ParticleManager>.Instance;

            GooPlace(_gooRoad + Vector3.up * 1.2f, GooHeading(_gooRoadWay));
            yield return Wait(8f);
            var character = Character();
            var custom = character.GetPlayerCharacterCustomize();
            var feet = GooHit(character.GetPlayerPosition());
            var side = Vector3.Cross(Vector3.up, _gooRoadWay).normalized;
            yield return Pin(feet - _gooRoadWay * 5f + side * 4f + Vector3.up * 3f, feet + _gooRoadWay * 4f);
            var usual = custom.GetCharacterColor();
            var calm = new List<float>();
            yield return GooFrames(3f, calm);
            var at = GooHit(feet + _gooRoadWay * 6f);
            particles.PopPlayPush(prefabs[0], at, Quaternion.identity, 1.5f);
            yield return Wait(0.5f);
            yield return Shot("D-splat");
            yield return Wait(0.5f);
            var one = custom.GetCharacterColor();
            yield return Wait(6f);
            var seven = custom.GetCharacterColor();
            var burst = new List<float>();
            for (int i = 0; i < 4; i++)
                particles.PopPlayPush(prefabs[i % 2 == 1 && prefabs[1] ? 1 : 0], GooHit(feet + Quaternion.Euler(0f, i * 90f + 20f, 0f) * _gooRoadWay * (8f + 3f * i)),
                                      Quaternion.identity, 1.5f);
            yield return GooFrames(3f, burst);
            float more = burst.Average() - calm.Average();
            Unpin();

            yield return Teleport(GooDocks);
            var here = Character().GetPlayerPosition();
            Vector3 sea = default;
            bool found = false;
            for (float r = 10f; r <= 80f && !found; r += 5f)
                for (int a = 0; a < 360 && !found; a += 20)
                {
                    var try_ = here + Quaternion.Euler(0f, a, 0f) * Vector3.forward * r;
                    if (ModSea.Depth(try_.x, try_.z) < 0.5) continue;
                    if (Physics.Raycast(new Vector3(try_.x, 100f, try_.z), Vector3.down, out var roof, 150f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                        && roof.point.y > ModSea.Surface(try_.x, try_.z) - 0.3) continue;
                    sea = new Vector3(try_.x, (float)ModSea.Surface(try_.x, try_.z), try_.z);
                    found = true;
                }
            if (found)
            {
                var toward = Vector3.ProjectOnPlane(sea - here, Vector3.up).normalized;
                var disc = GooShape(PrimitiveType.Cylinder, sea + toward * 3f + Vector3.up * 0.05f, new Vector3(3f, 0.02f, 3f));
                yield return Pin(sea - toward * 11f + Vector3.up * 6f, sea);
                yield return Wait(1f);
                particles.PopPlayPush(prefabs[2], sea, Quaternion.identity, 1.5f);
                yield return Wait(0.5f);
                yield return Shot("D-splash");
                Object.Destroy(disc);
                Unpin();
            }
            bool green = one.g > 0.9f && one.r < 0.5f;
            bool normal = Mathf.Abs(seven.r - usual.r) + Mathf.Abs(seven.g - usual.g) + Mathf.Abs(seven.b - usual.b) < 0.05f;
            GooData("D", green && normal && more < 2f && found,
                    $"tint usual={usual} at 1 s={one} at 7 s={seven}; 4 bursts {more:F2} ms a frame over calm ({calm.Average():F2} ms, worst {burst.Max():F1}); " +
                    $"sea for the splash {(found ? sea.ToString() : "not found")}; sight and sound judged from D-splat and D-splash");
        }

        // ------------------------------------------------------------------ E: tint by us

        private IEnumerator GooOwnTint()
        {
            GooPlace(_gooRoad + Vector3.up * 1.2f, GooHeading(_gooRoadWay));
            yield return Wait(8f);
            var character = Character();
            var custom = character.GetPlayerCharacterCustomize();
            var feet = GooHit(character.GetPlayerPosition());
            var usual = custom.GetCharacterColor();
            yield return Pin(feet + _gooRoadWay * 4f + Vector3.up * 2f, feet + Vector3.up);
            custom.SetCharacterColor(GooTint, true, 5f);
            yield return Wait(1f);
            var one = custom.GetCharacterColor();
            yield return Shot("E-tint");
            yield return Wait(6f);
            var seven = custom.GetCharacterColor();
            yield return PinnedShot("E-after");
            bool green = one.g > 0.9f && one.r < 0.5f;
            bool normal = Mathf.Abs(seven.r - usual.r) + Mathf.Abs(seven.g - usual.g) + Mathf.Abs(seven.b - usual.b) < 0.05f;
            GooData("E", green && normal, $"usual={usual} at 1 s={one} at 7 s={seven}");
        }

        // ------------------------------------------------------------------ F and G: a car

        private IEnumerator GooGreenCar()
        {
            yield return Teleport(GooFire);
            var from = Character().GetPlayerPosition();
            _gooCar = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && PlainCar(v))
                .OrderBy(v => (v.transform.position - from).sqrMagnitude).FirstOrDefault();
            if (!_gooCar) { GooSkip("F", "no parked car near the fire station"); yield break; }
            var renderers = _gooCar.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToList();
            Info($"DATA goospike F car '{_gooCar.name}' at {_gooCar.transform.position} shaders {string.Join(", ", renderers.SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => m.shader.name).Distinct())}");
            var kept = renderers.Select(r => { var block = new MaterialPropertyBlock(); r.GetPropertyBlock(block); return block; }).ToList();
            var at = _gooCar.transform.position;
            var eye = at + Quaternion.Euler(0f, GooHeading(_gooCar.transform.forward) + 45f, 0f) * Vector3.forward * 7f + Vector3.up * 3f;
            yield return Pin(eye, at + Vector3.up * 0.5f);
            GooPaint(renderers);
            yield return Wait(1f);
            yield return Shot("F-green");
            yield return Wait(6f);
            int ours = 0;
            foreach (var r in renderers)
            {
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                var colour = block.GetColor("_Color");
                if (Mathf.Abs(colour.g - GooTint.g) < 0.02f && Mathf.Abs(colour.r - GooTint.r) < 0.02f) ours++;
            }
            for (int i = 0; i < renderers.Count; i++) renderers[i].SetPropertyBlock(kept[i].isEmpty ? null : kept[i]);
            yield return Wait(1f);
            yield return PinnedShot("F-back");
            GooData("F", renderers.Count > 0 && ours == renderers.Count,
                    $"block still ours after 7 s on {ours} of {renderers.Count} renderers; green judged from F-green and F-back");
        }

        private IEnumerator GooSpin()
        {
            if (!_gooCar) { GooSkip("G", "no car from step F"); yield break; }
            var car = _gooCar;
            var results = new List<string>();
            bool yes = false;
            foreach (float kick in new[] { 1.6f, 2.0f })
            {
                var bodies = car.GetComponentsInChildren<Rigidbody>().Where(b => !b.isKinematic).ToList();
                if (bodies.Count == 0) { GooSkip("G", "the car has no moving body"); yield break; }
                var main = bodies.OrderByDescending(b => b.mass).First();
                var turn = Quaternion.LookRotation(_gooRoadWay) * Quaternion.Inverse(Quaternion.Euler(0f, main.rotation.eulerAngles.y, 0f));
                var pivot = main.position;
                var target = _gooRoad + Vector3.up * 1.2f;
                var poses = bodies.Select(b => (Body: b, At: target + turn * (b.position - pivot), Turn: turn * b.rotation)).ToList();
                car.transform.SetPositionAndRotation(target + turn * (car.transform.position - pivot), turn * car.transform.rotation);
                foreach (var (b, at, rotation) in poses)
                {
                    b.position = b.transform.position = at;
                    b.rotation = b.transform.rotation = rotation;
                    b.velocity = b.angularVelocity = Vector3.zero;
                }
                Physics.SyncTransforms();
                // The player stands off to the side, so the car's chunk stays.
                GooPlace(_gooRoad + Vector3.Cross(Vector3.up, _gooRoadWay).normalized * 6f + Vector3.up * 1.2f, GooHeading(_gooRoadWay));
                yield return Wait(3f);
                var start = Vector3.ProjectOnPlane(main.transform.forward, Vector3.up);
                var go = Vector3.ProjectOnPlane(main.transform.forward, Vector3.up).normalized;
                foreach (var b in bodies) { b.WakeUp(); b.velocity = go * 14f; }
                yield return Wait(0.3f);
                main.AddTorque(Vector3.up * kick, ForceMode.VelocityChange);
                float began = Time.time, tilt = 0f, turned = 0f;
                var marks = new[] { 0.5f, 1f, 2f };
                int next = 0;
                while (next < marks.Length)
                {
                    yield return new WaitForFixedUpdate();
                    tilt = Mathf.Max(tilt, Vector3.Angle(main.transform.up, Vector3.up));
                    if (Time.time - began < marks[next]) continue;
                    turned = Vector3.SignedAngle(start, Vector3.ProjectOnPlane(main.transform.forward, Vector3.up), Vector3.up);
                    results.Add($"kick {kick:F1} at {marks[next]:F1} s: turned {turned:F0} deg, speed {main.velocity.magnitude:F1} m/s, most tilt {tilt:F0} deg");
                    next++;
                }
                if (kick == 1.6f) yes = Mathf.Abs(turned) >= 30f && Mathf.Abs(turned) <= 150f && tilt <= 25f;
                yield return Wait(2f);
            }
            GooData("G", yes, string.Join("; ", results));
        }

        // ------------------------------------------------------------------ I: the alarm

        private static float GooAlarmGain(float distance)
        {
            float[] far = { 60f, 150f, 300f, 600f, 900f }, db = { 0f, -6f, -12f, -24f, -60f };
            if (distance <= far[0]) return 1f;
            if (distance >= far[far.Length - 1]) return 0f;
            int i = 0;
            while (distance > far[i + 1]) i++;
            return Mathf.Pow(10f, Mathf.Lerp(db[i], db[i + 1], (distance - far[i]) / (far[i + 1] - far[i])) / 20f);
        }

        private static float GooPeak(ChannelGroup group)
        {
            if (group.getDSP(CHANNELCONTROL_DSP_INDEX.HEAD, out var dsp) != RESULT.OK) return -1f;
            dsp.setMeteringEnabled(true, true);
            if (dsp.getMeteringInfo(IntPtr.Zero, out var output) != RESULT.OK) return -1f;
            float peak = 0f;
            for (int i = 0; i < output.numchannels; i++) peak = Mathf.Max(peak, output.peaklevel[i]);
            return peak;
        }

        private static void GooMust(RESULT result, string what)
        {
            if (result != RESULT.OK) throw new InvalidOperationException($"{what}: {result}");
        }

        private IEnumerator GooAlarmStep()
        {
            var spots = new[] { new Vector3(-743f, 90f, -167f), new Vector3(-714f, 100f, -170f), new Vector3(-714f, 100f, -225f),
                                new Vector3(-714f, 100f, -283f), new Vector3(-772f, 100f, -283f), new Vector3(-772f, 100f, -225f) };
            var tunes = Enumerable.Range(0, 6).Select(i =>
            {
                var rng = new Rng(0x60a1a2u + (uint)i * 7919u);
                return (float)(1 + rng.Range(0.003, 0.012) * rng.Sign());
            }).ToArray();

            byte[] data;
            using (var stream = typeof(SelfTest).Assembly.GetManifestResourceStream("goo-alarm-draft.mp3"))
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                data = copy.ToArray();
            }
            var core = RuntimeManager.CoreSystem;
            FMOD.Sound sound;
            var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                var info = new CREATESOUNDEXINFO { cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)), length = (uint)data.Length };
                GooMust(core.createSound(pin.AddrOfPinnedObject(), MODE.OPENMEMORY | MODE.CREATESAMPLE | MODE._3D | MODE.LOOP_NORMAL, ref info, out sound), "alarm");
            }
            finally { pin.Free(); }
            var bus = RuntimeManager.GetBus("bus:/SFX");
            // The mod's own sounds have locked the bus already when they are loaded.
            var locked = bus.lockChannelGroup();
            if (locked != RESULT.ERR_ALREADY_LOCKED) GooMust(locked, "SFX bus");
            GooMust(RuntimeManager.StudioSystem.flushCommands(), "flush");
            GooMust(bus.getChannelGroup(out var sfx), "SFX group");
            GooMust(core.createChannelGroup("DisastersSelfTest alarm", out var group), "group");
            GooMust(sfx.addGroup(group), "group in SFX");
            GooMust(core.getMasterChannelGroup(out var master), "master");
            var channels = new Channel[6];
            sound.getLength(out uint length, TIMEUNIT.MS);
            var places = new[] { (Name: "gate", At: GooGate), (Name: "docks", At: GooDocks), (Name: "museum", At: GooMuseum), (Name: "fire station", At: GooFire) };
            var level = new float[4];
            var power = new float[4];
            var peaks = new float[4];
            try
            {
                for (int p = 0; p < places.Length; p++)
                {
                    yield return Teleport(places[p].At);
                    // The place's own noise without the alarm, to tell what the alarm adds.
                    float quiet = 0f;
                    for (float t = Time.time; Time.time - t < 2f;) { quiet = Mathf.Max(quiet, GooPeak(master)); yield return null; }
                    var gains = new float[6];
                    float own = 0f, mix = 0f, sum = 0f;
                    for (float t = Time.time; Time.time - t < 8f;)
                    {
                        for (int i = 0; i < 6; i++)
                        {
                            gains[i] = 0f;
                            foreach (var camera in ModCameras.All)
                                if (camera.IsValid)
                                    gains[i] = Mathf.Max(gains[i], GooAlarmGain(Vector3.Distance(spots[i], camera.Camera.transform.position))
                                                                   * (camera.InAmbientTrigger ? 0.45f : 1f));
                        }
                        float scale = 1f / Mathf.Sqrt(Mathf.Max(1f, gains.Sum(g => g * g)));
                        sum = gains.Sum(g => g * g * scale * scale);
                        for (int i = 0; i < 6; i++)
                        {
                            float volume = 0.40f * gains[i] * scale * (float)Disasters.Tuning.Sirens * OwnSounds.Loud;
                            var place = new VECTOR { x = spots[i].x, y = spots[i].y, z = spots[i].z };
                            var still = new VECTOR();
                            if (!channels[i].hasHandle())
                            {
                                if (core.playSound(sound, group, true, out channels[i]) != RESULT.OK) continue;
                                channels[i].setPosition((uint)(i * 90) % Math.Max(1u, length), TIMEUNIT.MS);
                                channels[i].set3DMinMaxDistance(9000f, 10000f);
                                channels[i].set3DSpread(40f);
                                channels[i].setPitch(tunes[i]);
                                channels[i].set3DAttributes(ref place, ref still);
                                channels[i].setVolume(volume);
                                channels[i].setPaused(false);
                            }
                            else
                            {
                                channels[i].set3DAttributes(ref place, ref still);
                                channels[i].setVolume(volume);
                            }
                        }
                        own = Mathf.Max(own, GooPeak(group));
                        mix = Mathf.Max(mix, GooPeak(master));
                        yield return null;
                    }
                    level[p] = Mathf.Sqrt(sum);
                    power[p] = sum;
                    peaks[p] = mix;
                    Info($"DATA goospike I {places[p].Name}: gains {string.Join("/", gains.Select(g => g.ToString("F3")))}, sum of powers {sum:F3}, " +
                         $"peak our group {own:F4}, master {mix:F3} (master without the alarm {quiet:F3})");
                    for (int i = 0; i < 6; i++) { if (channels[i].hasHandle()) channels[i].stop(); channels[i].clearHandle(); }
                }
            }
            finally
            {
                foreach (var channel in channels) if (channel.hasHandle()) channel.stop();
                group.release();
                sound.release();
            }
            yield return Teleport(GooGate);
            for (int i = 0; i < 6; i++)
            {
                GooShape(PrimitiveType.Sphere, spots[i], Vector3.one * 4f);
                var near = Physics.OverlapSphere(spots[i], 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                Info($"DATA goospike I speaker {i} at {spots[i]} tune {tunes[i]:F4} colliders within 3 m: {string.Join(", ", near.Select(c => c.name).Take(4))}");
            }
            yield return Pin(new Vector3(-630f, 160f, -80f), new Vector3(-743f, 85f, -225f));
            yield return Wait(1f);
            yield return Shot("I-speakers");
            yield return Pin(new Vector3(-743f, 290f, -223f), new Vector3(-743f, 90f, -225f));
            yield return Wait(1f);
            yield return Shot("I-speakers-top");
            Unpin();
            float docks = 20f * Mathf.Log10(Mathf.Max(1e-4f, level[1]) / Mathf.Max(1e-4f, level[0]));
            float fire = 20f * Mathf.Log10(Mathf.Max(1e-4f, level[3]) / Mathf.Max(1e-4f, level[0]));
            GooData("I", peaks[0] >= 0f && peaks[0] < 1f && power.All(s => s <= 1.001f) && docks >= -14f && docks <= -6f,
                    $"gate peak {peaks[0]:F3}, sum of powers {string.Join("/", power.Select(s => s.ToString("F3")))} (gate/docks/museum/fire), " +
                    $"docks {docks:F1} dB and fire station {fire:F1} dB of the gate; markers judged from I-speakers");
        }
    }
}
#endif
