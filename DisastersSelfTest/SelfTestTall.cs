// Mode = tall: how tall tornados look. The same standing tornado as it was before (as tall as its size) and as it is now, from the
// street at 100, 250 and 500 m, from a beach, crossing the coast and from a mountain top; and where its foot stands on a lake.
using System;
using System.Collections;
using System.Linq;
using Disasters;
using Sky = Disasters.Storm;
using ModdingToolkit;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        // A usual one of each kind, by size.
        private const double UsualNormal = 120, UsualSuper = 430;

        // Name, the stretch of a normal one and of a super, and how far the land round it may raise the top.
        private static readonly (string Name, double Normal, double Super, double Raise)[] Looks =
        {
            ("old", 1, 1, 0), ("new", KindSpec.Normal.Stretch, KindSpec.Super.Stretch, Footing.RaiseMost),
        };

        private static readonly double CloudWas = KindSpec.Normal.CloudWider, PuffsWere = KindSpec.Normal.PuffsBigger;

        private IEnumerator Tall()
        {
            yield return Ready();
            HookLog(null);
            yield return SetTimeAndWait(DayTime);
            double lift = Tuning.Lift, strength = Tuning.Strength, wind = Tuning.Wind;
            Tuning.Lift = 0.01;
            Tuning.Strength = Tuning.Wind = 0;
            Sky.Off = false;
            try
            {
                yield return Guard("tall street normal", Street(TornadoKind.Normal), 150f);
                yield return Guard("tall street super", Street(TornadoKind.Super), 150f);
                Vector3 shore = new Vector3(725, 0, -40), side = new Vector3(815, 0, 299);
                var beach = (shore + Flat(100) * 180f - side).normalized;
                yield return Guard("tall beach", Scene("beach-normal", TornadoKind.Normal, side, side + beach * 200f, 14f), 90f);
                yield return Guard("tall beach super", Scene("beach-super", TornadoKind.Super, side, side + beach * 420f, 22f, true), 90f);
                foreach (float at in new[] { -130f, -30f, 60f, 180f })
                    yield return Guard($"tall coast {at}", Scene($"coast{at:+0;-0}", TornadoKind.Normal, side, shore + Flat(100) * at, 12f, true), 90f);
                yield return Guard("tall peak", Scene("peak-normal", TornadoKind.Normal, new Vector3(-560, 0, 430), new Vector3(-560, 0, 430) + Flat(240) * 450f, 0f), 90f);
                yield return Guard("tall high peak", Scene("highpeak-normal", TornadoKind.Normal, new Vector3(-35, 0, 610), new Vector3(-35, 0, 610) + Flat(180) * 450f, 0f), 90f);
                yield return Guard("tall high peak super", Scene("highpeak-super", TornadoKind.Super, new Vector3(-35, 0, 610), new Vector3(-35, 0, 610) + Flat(180) * 450f, 5f, true), 90f);
                yield return Guard("tall lake", Lake(), 90f);
            }
            finally
            {
                Tuning.Lift = lift;
                Tuning.Strength = strength;
                Tuning.Wind = wind;
                Look(1);
                Unpin();
                Engine.End();
            }
            Check("tall: no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            UnhookLog();
        }

        private static void Look(int i)
        {
            KindSpec.Normal.Stretch = Looks[i].Normal;
            KindSpec.Super.Stretch = Looks[i].Super;
            Footing.RaiseMost = Looks[i].Raise;
            foreach (var spec in new[] { KindSpec.Normal, KindSpec.Super })
            {
                spec.CloudWider = i == 0 ? 1 : CloudWas;
                spec.PuffsBigger = i == 0 ? 1 : PuffsWere;
            }
        }

        private IEnumerator Stay(Vector3 at)
        {
            Character().SetPlayerPositionAndRotation(OnGround(at, 1.2f), Character().GetPlayerRotation(), true);
            yield return Wait(1f);
            Character().SetPlayerPositionAndRotation(OnGround(at, 1.2f), Character().GetPlayerRotation(), true);
        }

        // One standing at the end of the street, the player moved off along it.
        private IEnumerator Street(TornadoKind kind)
        {
            var home = new Vector3(250, 0, -100);
            yield return Teleport(OnGround(home, 0f));
            // The way with the clearest view.
            float best = 10f;
            int most = -1;
            for (float yaw = -30f; yaw <= 60f; yaw += 5f)
            {
                int clear = 0;
                var eye = OnGround(home, 4f);
                for (float up = 10f; up <= 90f; up += 20f)
                    if (!Physics.Linecast(eye, OnGround(home + Flat(yaw) * 220f, up), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) clear++;
                if (clear > most) { most = clear; best = yaw; }
            }
            Info($"DATA tall street yaw {best:F0}, {most} of 5 clear");
            string name = kind == TornadoKind.Super ? "street-super" : "street-normal";
            yield return Scene(name + "-100m", kind, home, home + Flat(best) * 100f, 24f);
            yield return Scene(name + "-250m", kind, home, home + Flat(best) * 250f, 18f, true);
            yield return Scene(name + "-500m", kind, home, home + Flat(best) * 500f, 14f, true);
        }

        // The player where they stand, seen from just behind, with the tornado in front: once for each look.
        private IEnumerator Scene(string name, TornadoKind kind, Vector3 player, Vector3 foot, float up, bool near = false)
        {
            if (near) yield return Stay(player); else yield return Teleport(OnGround(player, 0f));
            if (near) yield return Wait(3f);
            Look(1);
            Engine.End();
            yield return Frames(2);
            _stage = OnGround(foot);
            var plan = Standing(kind, kind == TornadoKind.Super ? UsualSuper : UsualNormal);
            Engine.Start(plan, plan.PlannedArrival + 5);
            Sky.Request();
            yield return Stay(player);
            var way = Quaternion.LookRotation(new Vector3(foot.x - player.x, 0, foot.z - player.z)) * Quaternion.Euler(-up, 0f, 0f) * Vector3.forward;
            var flat = new Vector3(way.x, 0, way.z).normalized;
            var eye = OnGround(player, 0f) - flat * 5f + Vector3.up * 3f + Vector3.Cross(Vector3.up, flat) * 1.2f;
            if (Ground.Terrain(eye.x, eye.z, out var h)) eye.y = Mathf.Max(eye.y, (float)h + 1.5f);
            Character().SetPlayerPositionAndRotation(OnGround(player, 1.2f), Quaternion.LookRotation(flat), true);
            yield return Pin(eye, eye + way * 100f);
            // The storm's sky comes in over some seconds: both looks under the same one.
            yield return Wait(14f);
            for (int i = 0; i < Looks.Length; i++)
            {
                Look(i);
                yield return Wait(1.6f);
                var v = Engine.Vortexes.FirstOrDefault()?.Vortex;
                if (v == null) { Check($"tall {name}: it is there", false); yield break; }
                var scenery = Engine.Vortexes[0].View.Scenery;
                var camera = ModCameras.All.First(c => c.LocalPlayerId == 0).Camera;
                Info($"DATA tall {name} {Looks[i].Name}: size {v.Life.Height:F0}, {v.Life.Tall:F0} m tall, foot at {v.Foot.y:F1}, top at {v.Foot.y + v.Life.Tall:F0}, eye {eye.y:F0}; " +
                     $"puffs cloud {scenery.Cloud?.Puffs.Shown} dust {scenery.Ring?.Dust.Shown} bits {scenery.Ring?.Debris.Shown} props {scenery.Props.Shown}; far plane {camera.farClipPlane:F0}");
                yield return Shot($"tall-{name}-{Looks[i].Name}");
            }
            Look(1);
        }

        private IEnumerator Lake()
        {
            var pond = new Vector3(541, 0, -226);
            yield return Scene("lake-normal", TornadoKind.Normal, pond + new Vector3(110, 0, 60), pond, 5f);
            var foot = Engine.Vortexes[0].Vortex.Foot;
            bool bed = Ground.Terrain(foot.x, foot.z, out var h);
            Check("tall: on a lake it stands on the water", bed && Math.Abs(foot.y - 38.9) < 0.3 && h < foot.y - 0.5, $"foot {foot.y:F1}, bed {h:F1}, water 38.9");
            var model = Engine.Vortexes[0].View.Model.Root.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name == "Tornado");
            Info($"DATA tall funnel mesh readable {(model && model.sharedMesh ? model.sharedMesh.isReadable.ToString() : "none")}");
        }
    }
}
