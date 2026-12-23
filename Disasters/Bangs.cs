using System;
using System.Collections.Generic;
using FMOD.Studio;
using FMODUnity;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>Crashes, metal, wood and glass round the tornados, from the game's own sounds. First from what the held cars
    /// and things really hit, then from the junk in the funnel.</summary>
    internal static class Bangs
    {
        private static readonly string[] CarHits = { "event:/Impacts/Impacts_CarCrash", "event:/Impacts/Impacts_Metal_Appliance", "event:/Vehicles/Vehicle_WindowSmash" };
        private static readonly string[] ThingHits = { "event:/Impacts/Impacts_Metal_Medium", "event:/Impacts/Impacts_WoodCrate", "event:/Impacts/Impacts_Metal_Bin", "event:/Impacts/Impacts_Plank" };
        private static readonly string[] Junk =
        {
            "event:/Impacts/Impacts_Metal", "event:/Impacts/Impacts_Metal_Medium", "event:/Impacts/Impacts_MetalFence_ConstructionSite",
            "event:/Impacts/Impacts_Bin_Large", "event:/Impacts/Impacts_Plank", "event:/Impacts/Impacts_WoodCrateSmash",
            "event:/Impacts/Impacts_Tree", "event:/Impacts/Impacts_WoodFence", "event:/Impacts/Impacts_BrickWoodRubble",
            "event:/Vehicles/Vehicle_WindowSmash", "event:/Impacts/Impacts_CarCrash",
        };
        private static readonly string[] Big =
        {
            "event:/Impacts/Impacts_WreckingBall", "event:/Impacts/Impacts_Metal_SpaceshipPart_Dulled_Large",
            "event:/Objects/ConstructionJob/Objects_ConstructionJob_WallCollapse_Wood",
            "event:/Objects/ConstructionJob/Objects_ConstructionJob_WallCollapse_Roof",
        };

        private static readonly string[] Groans = { Big[0], Big[1] };
        private const double GroanPitch = 0.6;
        // The wrecking ball is faint unless told how hard it hit, and then so much louder that it takes less volume.
        private const float BallImpact = 30f;
        private const double BallVolume = 0.35;

        private static readonly Dictionary<string, bool> Known = new Dictionary<string, bool>();
        private static readonly Dictionary<int, BangPlan> Plans = new Dictionary<int, BangPlan>();
        private static readonly Dictionary<int, Vector3> Speeds = new Dictionary<int, Vector3>();
        private static readonly List<EventInstance> Playing = new List<EventInstance>();
        private static double _nextHit;
        private static bool _broken;

        /// <summary>For the self-test and the shakes: how many, and the last big one.</summary>
        internal static int Hits, Loose, Bigs, MostAtOnce;
        internal static Vector3 BigAt;

        // One tornado's share of the counters, logged when it is gone.
        private sealed class Tally { internal int Hits, Loose, Bigs, MostAtOnce, ShakesBefore; }
        private static readonly Dictionary<int, Tally> Tallies = new Dictionary<int, Tally>();
        private static readonly List<int> Gone = new List<int>();

        internal static void Tick()
        {
            if (_broken) return;
            try
            {
                for (int i = Playing.Count - 1; i >= 0; i--)
                {
                    if (Playing[i].isValid() && Playing[i].getPlaybackState(out var state) == FMOD.RESULT.OK && state != PLAYBACK_STATE.STOPPED) continue;
                    Playing.RemoveAt(i);
                }
                double now = Engine.Clock.Now;
                LogGone();
                foreach (var live in Engine.Vortexes)
                {
                    var v = live.Vortex;
                    if (!Tallies.TryGetValue(v.Entry.Id, out var tally)) Tallies[v.Entry.Id] = tally = new Tally { ShakesBefore = NearView.Shaken };
                    tally.MostAtOnce = Math.Max(tally.MostAtOnce, Playing.Count);
                    if (v.Entry.EndedAt.HasValue || v.Age < 0) continue;
                    if (!Plans.TryGetValue(v.Entry.Id, out var plan)) Plans[v.Entry.Id] = plan = new BangPlan(v.Entry.Plan.Seed);
                    double h = v.Life.Height;
                    if (!plan.Ask(now, Distance(v.Foot), h, v.Gust, out var kind)) continue;
                    double angle = plan.Between(0, 2 * Math.PI), out_ = plan.Between(0.1, 0.45) * h;
                    var at = v.Foot + new Vector3((float)(out_ * Math.Cos(angle)), (float)plan.Between(2, Math.Min(40, 0.3 * h)), (float)(out_ * Math.Sin(angle)));
                    var set = kind == BangKind.Big ? Big : Junk;
                    var path = set[plan.Pick(set.Length)];
                    double pitch = plan.Between(0.8, 1.1);
                    // The game has no creak or groan of metal by name: these two, played low, stand in for one.
                    if (path == Groans[0] || path == Groans[1]) pitch = GroanPitch;
                    bool ball = path == Big[0];
                    double volume = BangPlan.Volume(kind, Distance(at), h) * (ball ? BallVolume : 1);
                    if (!Play(path, at, volume, pitch, ball ? BallImpact : 0f)) continue;
                    if (kind == BangKind.Big) { Bigs++; tally.Bigs++; BigAt = at; } else { Loose++; tally.Loose++; }
                    tally.MostAtOnce = Math.Max(tally.MostAtOnce, Playing.Count);
                }
            }
            catch (Exception e) { Break(e); }
        }

        /// <summary>A physics step: what lost much speed at once has hit something.</summary>
        internal static void Step()
        {
            if (_broken) return;
            try
            {
                double now = Engine.Clock.Now;
                foreach (var held in ObjectCatch.Entries.Values)
                {
                    if (!held.Lifted || !held.Main || held.Pull == null) { Speeds.Remove(held.Id); continue; }
                    var speed = held.Main.velocity;
                    bool known = Speeds.TryGetValue(held.Id, out var before);
                    Speeds[held.Id] = speed;
                    double lost = known ? (speed - before).magnitude : 0;
                    if (lost < BangPlan.HitSpeed || now < _nextHit || Tuning.Bangs <= 0) continue;
                    var set = held.Vehicle ? CarHits : ThingHits;
                    var at = held.Main.position;
                    if (!Play(set[(held.Id & 0x7fffffff) % set.Length], at, BangPlan.Volume(BangKind.Hit, Distance(at), held.Pull.Vortex.Life.Height, lost), held.Vehicle ? 0.9 : 1)) continue;
                    _nextHit = now + BangPlan.HitGap;
                    Hits++;
                    if (Tallies.TryGetValue(held.Pull.Vortex.Entry.Id, out var tally))
                    {
                        tally.Hits++;
                        tally.MostAtOnce = Math.Max(tally.MostAtOnce, Playing.Count);
                    }
                }
            }
            catch (Exception e) { Break(e); }
        }

        internal static void End()
        {
            foreach (var pair in Tallies) Log(pair.Key, pair.Value);
            Tallies.Clear();
            // What still sounds fades by itself: they are all one-shots.
            Playing.Clear();
            Plans.Clear();
            Speeds.Clear();
        }

        private static void LogGone()
        {
            Gone.Clear();
            foreach (var id in Tallies.Keys)
            {
                bool live = false;
                foreach (var one in Engine.Vortexes) live |= one.Vortex.Entry.Id == id;
                if (!live) Gone.Add(id);
            }
            foreach (var id in Gone)
            {
                Log(id, Tallies[id]);
                Tallies.Remove(id);
                Plans.Remove(id);
            }
        }

        private static void Log(int id, Tally t) =>
            Plugin.Write.LogInfo($"tornado {id} is gone: {t.Hits} hit bangs, {t.Loose} loose, {t.Bigs} big, {t.MostAtOnce} at once at most; " +
                                 $"{NearView.Shaken - t.ShakesBefore} shakes while it was there");

        private static void Break(Exception e)
        {
            _broken = true;
            Plugin.Write.LogWarning("no more bangs: " + e);
            End();
        }

        private static double Distance(Vector3 at)
        {
            double least = 1e6;
            foreach (var camera in ModCameras.All)
                if (camera.IsValid && camera.Camera.isActiveAndEnabled) least = Math.Min(least, Vector3.Distance(camera.Camera.transform.position, at));
            return least;
        }

        // Older builds lack some of them: those are skipped.
        private static bool Usable(string path)
        {
            if (Known.TryGetValue(path, out bool ok)) return ok;
            try
            {
                var description = RuntimeManager.GetEventDescription(path);
                ok = description.isValid() && description.isOneshot(out bool oneShot) == FMOD.RESULT.OK && oneShot;
            }
            catch (Exception) { ok = false; }
            if (!ok) Plugin.Write.LogInfo("no " + path + " in this game: its bang is left out");
            return Known[path] = ok;
        }

        private static bool Play(string path, Vector3 at, double volume, double pitch, float impact = 0f)
        {
            if (volume < 0.03 || Playing.Count >= BangPlan.MostVoices || !Usable(path)) return false;
            var instance = RuntimeManager.CreateInstance(path);
            // Our own fade by distance, so it is heard as far as the plan says.
            instance.setProperty(EVENT_PROPERTY.MINIMUM_DISTANCE, 40f);
            instance.setProperty(EVENT_PROPERTY.MAXIMUM_DISTANCE, 4000f);
            instance.set3DAttributes(RuntimeUtils.To3DAttributes(at));
            instance.setVolume((float)Math.Min(2, volume));
            instance.setPitch((float)pitch);
            if (impact > 0f) instance.setParameterByName("ImpactVelocity", impact);
            instance.start();
            instance.release();
            Playing.Add(instance);
            MostAtOnce = Math.Max(MostAtOnce, Playing.Count);
            return true;
        }
    }
}
