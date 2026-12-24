// The longest look rounds of a section: whether B63's longest is one hitch or comes again. The mod's LookStep is timed from outside,
// so nothing here is inside the mod's own measurement.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Disasters;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private struct ScanBefore
        {
            internal long Ticks;
            internal string Stage;
            internal int Found, Judged, Collections;
        }

        private PatchGroup _scanHooks;
        private static readonly List<(double Ms, string What)> Scans = new List<(double Ms, string What)>();
        private static int _scanNumber;

        private void ScansOn()
        {
            Scans.Clear();
            _scanNumber = 0;
            _scanHooks = ModPatches.Group(this, "test scans " + (++_groups), g =>
                g.Patch(g.Method(typeof(ObjectCatch), "LookStep", typeof(double)),
                        prefix: new HarmonyMethod(typeof(SelfTest), nameof(ScanStarts)),
                        postfix: new HarmonyMethod(typeof(SelfTest), nameof(ScanEnds))));
            Check("the look rounds are timed", _scanHooks.Active, _scanHooks.Error);
        }

        private void ScansOff()
        {
            _scanHooks?.Harmony.UnpatchSelf();
            _scanHooks = null;
        }

        private static object OfCatch(string name) => typeof(ObjectCatch).GetField(name, BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);

        private static void ScanStarts(out ScanBefore __state)
        {
            __state = new ScanBefore
            {
                Stage = OfCatch("_look").ToString(), Found = ((ICollection)OfCatch("Found")).Count, Judged = (int)OfCatch("_judged"),
                Collections = GC.CollectionCount(0),
            };
            __state.Ticks = Stopwatch.GetTimestamp();
        }

        private static void ScanEnds(ScanBefore __state)
        {
            double ms = (Stopwatch.GetTimestamp() - __state.Ticks) * 1000.0 / Stopwatch.Frequency;
            // A step with no round to do is not a look.
            if (!ObjectCatch.Looked) return;
            _scanNumber++;
            // An idle one starts a new round in this very call.
            string stage = __state.Stage == "Idle" ? "new round" : __state.Stage;
            string bodies = "";
            if (__state.Stage == "Find") bodies = $", {((HashSet<int>)OfCatch("Seen")).Count} owners looked at, {((ICollection)OfCatch("Found")).Count} to judge";
            else if (__state.Stage == "Judge")
            {
                int left = ((ICollection)OfCatch("Found")).Count;
                bodies = $", {(left > 0 ? (int)OfCatch("_judged") : __state.Found) - __state.Judged} of {__state.Found} judged, {(int)OfCatch("_takenNow")} taken";
            }
            Scans.Add((ms, $"at {Time.fixedTime:F2} s, step {stage}, round {(int)OfCatch("_rounds")} of its tornado, look {_scanNumber} of the launch" +
                           (_scanNumber == 1 ? " (the FIRST after loading)" : "") + bodies +
                           (GC.CollectionCount(0) > __state.Collections ? ", memory was collected" : ", no memory collected")));
        }

        // The five longest since the last report.
        private static void ScanReport(string id)
        {
            Info($"DATA {id} scans: {Scans.Count} timed, {Scans.Count(s => s.Ms >= 3.0)} of 3 ms or more");
            foreach (var (ms, what) in Scans.OrderByDescending(s => s.Ms).Take(5)) Info($"DATA {id} scan {ms:F2} ms {what}");
            Scans.Clear();
        }
    }
}
