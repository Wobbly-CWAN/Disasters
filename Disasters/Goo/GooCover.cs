using System;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The cover (plan-goo-9 1.4): green ground and roofs round the plant, drawn by the goo pool's tiles round the
    /// cameras. No puddles: it does not touch the bar, and it leaves as the bar empties. Its numbers are not const, so the
    /// self-test can set them.</summary>
    internal static class GooCover
    {
        internal static bool On = true;
        /// <summary>How far from a camera tiles are made (flat), and how near one a tile has half-metre cells.</summary>
        internal static double Reach = 220, FineWithin = 64;
        /// <summary>A new tile's rows of 16 rays looked at in one frame; 8 once a whole tile took over
        /// <see cref="SlowSurveyMs"/>.</summary>
        internal static int SurveyRows = 16;
        internal static double SlowSurveyMs = 0.6;

        private const int MostEyes = 8;

        /// <summary>Null when no cover lies.</summary>
        internal static CoverRules Rules { get; private set; }

        /// <summary>Seconds since the blow, standing still once the leak is shut off; the share of the bar's goo still lying.</summary>
        internal static double Since { get; private set; }
        internal static double Lying { get; private set; } = 1;

        internal static readonly Vector3[] Eyes = new Vector3[MostEyes];
        internal static int EyeCount { get; private set; }

        private static double _blow;

        // For the log and the self-test.
        internal static int Made, Rays, NoSlot, Rebuilds, Rows;
        internal static double SurveyWorst, MsSum, MsWorst;
        internal static int FarMade, FarBuilds, FarNoSlot, FarBySky, FarByTerrain, FarByMap;
        internal static double FarSurveyWorst, FarBuildWorst;

        internal static void Begin(GooPlan plan)
        {
            Clear();
            Rules = new CoverRules(plan.Seed, plan.Size);
            _blow = plan.Bursts[0].Time;
            Since = 0;
            Lying = 1;
            Made = Rays = NoSlot = Rebuilds = 0;
            SurveyWorst = MsSum = MsWorst = 0;
            FarMade = FarBuilds = FarNoSlot = FarBySky = FarByTerrain = FarByMap = 0;
            FarSurveyWorst = FarBuildWorst = 0;
            Rows = Math.Max(1, Math.Min(16, SurveyRows));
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
                GooPool.FarFrame();
            }
            catch (Exception e)
            {
                Plugin.Write.LogWarning("the goo's cover stops: " + e);
                Clear();
            }
        }

        /// <summary>A level as it is drawn, in eighths, so that tiles drawn at different moments meet.</summary>
        internal static int StepAt(double d) => CoverRules.Step(CoverRules.Level(Since, Math.Max(0, d), Lying));

        /// <summary>The cover's term of the pool's field at a place, on ground that can take it.</summary>
        internal static double FieldAt(double x, double z)
        {
            if (Rules == null) return 0;
            int step = StepAt(CoverRules.Distance(x, z));
            return step <= 0 ? 0 : Rules.Field(x, z, (double)step / CoverRules.Steps);
        }

        internal static void Timed(double ms)
        {
            Rebuilds++;
            MsSum += ms;
            MsWorst = Math.Max(MsWorst, ms);
        }

        internal static string Report() =>
            FormattableString.Invariant($"goo cover: {Made} tiles made, {Rays} rays, worst survey {SurveyWorst:F2} ms ({Rows} rows a frame), ") +
            FormattableString.Invariant($"{Rebuilds} rebuilds, mean {(Rebuilds > 0 ? MsSum / Rebuilds : 0):F2} ms, worst {MsWorst:F2} ms; no slot {NoSlot}; ") +
            FormattableString.Invariant($"far: {FarMade} tiles surveyed (nodes {FarBySky} by the sky, {FarByTerrain} by the terrain, {FarByMap} by the map), ") +
            FormattableString.Invariant($"worst survey {FarSurveyWorst:F2} ms, {FarBuilds} builds, worst {FarBuildWorst:F2} ms, no slot {FarNoSlot}");

        /// <summary>All of it gone at once. Harmless twice.</summary>
        internal static void Clear()
        {
            if (Rules != null && Made > 0) Plugin.Write.LogInfo(Report());
            Rules = null;
            GooPool.DropCover();
        }
    }
}
