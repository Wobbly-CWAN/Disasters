using System;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The cover (plan-goo-9 1.4, plan-goo-10): green ground and roofs round the plant, pieces in the goo pool's tiles
    /// round the cameras. No puddles: it does not touch the bar, and it leaves as the bar empties. Its numbers are not const, so the
    /// self-test can set them.</summary>
    internal static class GooCover
    {
        internal static bool On = true;
        /// <summary>How far from a camera tiles are made (flat), and how near one a tile has half-metre cells.</summary>
        internal static double Reach = 220, FineWithin = 64;
        /// <summary>How near a camera a tile's pieces are combined by 4 m squares; beyond, by 8 m ones.</summary>
        internal static double MiddleWithin = 130;
        /// <summary>False: no tile is drawn coarser than <see cref="MergeRules.Middle"/> with every piece its own (for comparing).</summary>
        internal static bool Combine
        {
            get => _combine;
            set
            {
                if (_combine == value) return;
                _combine = value;
                GooPool.CoverAllDirty();
            }
        }

        private static bool _combine = true;

        /// <summary>The cover's smoothness by distance from a camera: within the first, between the two, beyond. Shiny at
        /// every distance (owner: "we'll leave the shininess on"); it was 0.9, 0.6, 0.2 for a matt far cover.</summary>
        internal static float[] Gloss = { 0.9f, 0.9f, 0.9f };
        internal static double WetWithin = 40, MattBeyond = 56;
        /// <summary>The cover's glow, to match the goo on the chimneys (owner: "a more emmisive bright green"): the wet goo's
        /// emission times <see cref="Glow"/>, and the ramp's grey in the body and in the light band of the outline. The
        /// splats' own are 1, 0.36 and 1. Call GooPool.CoverGlow after setting them.</summary>
        internal static float Glow = 1.3f, Body = 0.65f, Rim = 1f;
        /// <summary>A frame starts no more sites once it has cast this many rays; <see cref="SlowRays"/> once a frame's looking
        /// took over <see cref="SlowLookMs"/>.</summary>
        internal static int MostRays = 120, SlowRays = 60;
        internal static double SlowLookMs = 0.6;
        /// <summary>The first piece of each kind of place is kept within this of <see cref="Watch"/>.</summary>
        internal static double WatchWithin = 150;

        private static bool _merge = true;

        /// <summary>The pieces are drawn merged, as metaballs (plan-goo-13); false: each as its own dome. Setting it draws
        /// every tile again.</summary>
        internal static bool Merge
        {
            get => _merge;
            set
            {
                if (_merge == value) return;
                _merge = value;
                GooPool.CoverAllDirty();
            }
        }

        /// <summary>A frame starts no further tile's mesh once its meshes took this long.</summary>
        internal static double EmitBudgetMs = 1.5;
        /// <summary>And this long while a near tile has waited more than <see cref="NearAfter"/> seconds since something
        /// landed on it.</summary>
        internal static double NearBudgetMs = 3, NearAfter = 0.7;
        /// <summary>The most a frame's meshes take when near tiles would otherwise be late (<see cref="LandRules.EmitsDue"/>).</summary>
        internal static double NearHardMs = 6;

        private const int MostEyes = 8;

        /// <summary>Null when no cover lies.</summary>
        internal static CoverRules Rules { get; private set; }

        /// <summary>When the cover's sites land; set with <see cref="Rules"/>.</summary>
        internal static LandRules Lands { get; private set; }

        /// <summary>Seconds since the blow, standing still once the leak is shut off; the share of the bar's goo still lying.</summary>
        internal static double Since { get; private set; }
        internal static double Lying { get; private set; } = 1;

        internal static readonly Vector3[] Eyes = new Vector3[MostEyes];
        internal static int EyeCount { get; private set; }

        private static double _blow;

        /// <summary>The leak's.</summary>
        internal static uint Seed { get; private set; }

        /// <summary>The rays a frame as they are now.</summary>
        internal static int RaysAFrame;

        // For the log and the self-test.
        internal static int Made, Rays, NoSlot, Emits;
        internal static double LookWorst, MsSum, MsWorst;
        internal static readonly int[] Pieces = new int[BlobRules.Kinds];
        internal static int NotWanted, NoHit, Steep, Moving, Wet, RimMiss, OffPlane, Second, SecondKept, Fills, FillsKept, Nudges, NudgesKept;
        /// <summary>The self-test's places, the first met of each: ground found by a second look, a kerb (a big off the plane
        /// with smalls kept), a roof's edge (a big on a building whose rim missed). <see cref="Watch"/> is set by it.</summary>
        internal const int Thin = 0, Kerb = 1, Roof = 2;
        internal static Vector3 Watch;
        internal static readonly Vector3[] Kept = new Vector3[3];
        internal static readonly bool[] Has = new bool[3];
        internal static int FarMade, FarBuilds, FarNoSlot, FarBySky, FarByTerrain, FarByMap;
        internal static double FarSurveyWorst, FarBuildWorst;

        internal static void Begin(GooPlan plan)
        {
            Clear();
            Seed = plan.Seed;
            Rules = new CoverRules(plan.Seed, plan.Size);
            Lands = new LandRules(plan);
            GooPool.LandReset();
            _blow = plan.Bursts[0].Time;
            Since = 0;
            Lying = 1;
            Made = Rays = NoSlot = Emits = 0;
            LookWorst = MsSum = MsWorst = 0;
            MergeRules.Dropped = MergeRules.Overruns = MergeRules.Given = MergeRules.Balls = 0;
            NotWanted = NoHit = Steep = Moving = Wet = RimMiss = OffPlane = Second = SecondKept = Fills = FillsKept = Nudges = NudgesKept = 0;
            Array.Clear(Pieces, 0, Pieces.Length);
            Array.Clear(Has, 0, Has.Length);
            GooWalls.Reset();
            FarMade = FarBuilds = FarNoSlot = FarBySky = FarByTerrain = FarByMap = 0;
            FarSurveyWorst = FarBuildWorst = 0;
            RaysAFrame = MostRays;
        }

        internal static void Frame(double age, double stoppedAt)
        {
            if (Rules == null) return;
            if (!On || !GooPool.Working)
            {
                GooPool.DropCover();
                return;
            }
            try
            {
                Since = Math.Min(age, stoppedAt) - _blow;
                Lying = GooEvent.Cleaning ? Math.Max(0, Math.Min(1, 1 - GooClean.Ledger.Progress)) : 1;
                EyeCount = 0;
                var cameras = ModCameras.All;
                for (int i = 0; i < cameras.Count && EyeCount < MostEyes; i++)
                    if (cameras[i].IsValid && cameras[i].Camera.isActiveAndEnabled) Eyes[EyeCount++] = cameras[i].Camera.transform.position;
                GooPool.CoverFrame();
                GooSlow.Mark(GooSlow.Part.CoverNear);
                GooPool.FarFrame();
                GooSlow.Mark(GooSlow.Part.CoverFar);
                // Mops and hoses on it, on this machine only.
                GooWipe.Frame(Time.deltaTime);
            }
            catch (Exception e)
            {
                Plugin.Write.LogWarning("the goo's cover stops: " + e);
                Clear();
            }
        }

        /// <summary>A level as it is drawn, in eighths, so that tiles drawn at different moments meet.</summary>
        internal static int StepAt(double d) => StepAt(d, Since);

        private static int StepAt(double d, double since) =>
            Lands == null ? 0 : CoverRules.Step(Lands.Level(since, Math.Max(0, d)) * CoverRules.Left(Lying));

        /// <summary>A near tile's level: what has landed is shown whole, less what the clean-up took.</summary>
        internal static int LieStep => CoverRules.Step(CoverRules.Left(Lying));

        /// <summary>The far layer's field at a place, on ground that can take it.</summary>
        internal static double FieldAt(double x, double z) => FieldAt(x, z, Since);

        /// <summary>The same as it will be at a time after the blow.</summary>
        internal static double FieldAt(double x, double z, double since)
        {
            if (Rules == null) return 0;
            int step = StepAt(CoverRules.Distance(x, z), since);
            return step <= 0 ? 0 : Rules.Field(x, z, (double)step / CoverRules.Steps);
        }

        internal static void Keep(int kind, Vector3 at)
        {
            if (Has[kind]) return;
            double dx = at.x - Watch.x, dz = at.z - Watch.z;
            if (dx * dx + dz * dz > WatchWithin * WatchWithin) return;
            Has[kind] = true;
            Kept[kind] = at;
        }

        internal static void Timed(double ms)
        {
            Emits++;
            MsSum += ms;
            MsWorst = Math.Max(MsWorst, ms);
        }

        internal static string Report() =>
            FormattableString.Invariant($"goo cover: {Made} tiles made, pieces {Pieces[0]} big, {Pieces[1]} small, {Pieces[2]} dabs; {NotWanted} sites not wanted; ") +
            FormattableString.Invariant($"failed: rim miss {RimMiss}, off plane {OffPlane}, steep {Steep}, moving {Moving}, wet {Wet}, no hit {NoHit}; ") +
            FormattableString.Invariant($"second looks {Second} tried, {SecondKept} kept; fillers {Fills} tried, {FillsKept} kept; nudges {Nudges} tried, {NudgesKept} kept; {Rays} rays, worst looking {LookWorst:F2} ms in a frame ({RaysAFrame} rays a frame); ") +
            FormattableString.Invariant($"{Emits} emits, mean {(Emits > 0 ? MsSum / Emits : 0):F2} ms, worst {MsWorst:F2} ms; merge: {MergeRules.Given} pieces as {MergeRules.Balls} balls, layers dropped {MergeRules.Dropped}, overruns {MergeRules.Overruns}; no slot {NoSlot}; ") +
            FormattableString.Invariant($"far: {FarMade} tiles surveyed (nodes {FarBySky} by the sky, {FarByTerrain} by the terrain, {FarByMap} by the map), ") +
            FormattableString.Invariant($"worst survey {FarSurveyWorst:F2} ms, {FarBuilds} builds, worst {FarBuildWorst:F2} ms, no slot {FarNoSlot}");

        /// <summary>All of it gone at once. Harmless twice.</summary>
        internal static void Clear()
        {
            if (Rules != null && Made > 0)
            {
                Plugin.Write.LogInfo(Report());
                Plugin.Write.LogInfo(GooErupt.Landings());
                if (GooWalls.On) Plugin.Write.LogInfo(GooWalls.Report());
            }
            Rules = null;
            Lands = null;
            GooPool.DropCover();
            GooPool.ForgetWiped();
            GooPool.LandReset();
            GooWipe.Forget();
        }
    }
}
