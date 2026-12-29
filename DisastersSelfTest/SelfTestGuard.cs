// Mode = coast and jobs run on a PC someone else may be at. The game's keyboard, mouse and gamepads are switched off for the run, the
// test's own tornado is followed by its id, and a tornado it didn't start, an open menu or a driver out of the seat fail loudly.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const string Intruder = "someone else is using the game";

        private readonly HashSet<int> _mine = new HashSet<int>();
        private int _mineId;
        // What was seen, once something was: the rest of the run isn't to be trusted.
        private static string _intruder;
        private bool _guarding, _mustSit;
        private int _satPicked;
        private float _outFor;
        private PatchGroup _noInput;

        private static bool NoKey(ref bool __result) => __result = false;

        private void GuardOn()
        {
            _noInput = ModPatches.Group(this, "test no input " + (++_groups), g =>
            {
                var no = new HarmonyMethod(typeof(SelfTest), nameof(NoKey));
                foreach (var name in new[] { "GetKey", "GetKeyDown" }) g.Patch(g.Method(typeof(Input), name, typeof(KeyCode)), prefix: no);
                foreach (var name in new[] { "GetMouseButton", "GetMouseButtonDown" }) g.Patch(g.Method(typeof(Input), name, typeof(int)), prefix: no);
            });
            Check("guard: keys are ignored", _noInput.Active, _noInput.Error);
            _intruder = null;
            _mine.Clear();
            Engine.StopAll();
            Engine.End();
            _guarding = true;
            StartCoroutine(GuardWatch());
        }

        private void GuardOff()
        {
            _guarding = _mustSit = false;
            Controllers(true);
            _noInput?.Harmony.UnpatchSelf();
            _noInput = null;
        }

        private static void Controllers(bool on)
        {
            if (!Rewired.ReInput.isReady) return;
            var all = Rewired.ReInput.controllers;
            if (all.Keyboard != null) all.Keyboard.enabled = on;
            if (all.Mouse != null) all.Mouse.enabled = on;
            // Game Pass: the game's list can change while it is read, as a local player leaves.
            try
            {
                foreach (var pad in ModInterop.Items<Rewired.Joystick>(all.Joysticks)) pad.enabled = on;
            }
            catch (Exception) { }
        }

        private IEnumerator GuardWatch()
        {
            while (_guarding)
            {
                // Each frame: a pad may be plugged in or woken during the run.
                Controllers(false);
                if (_intruder == null)
                {
                    var other = Engine.Vortexes.FirstOrDefault(v => !_mine.Contains(v.Vortex.Entry.Id));
                    if (other != null) Intruded($"tornado {other.Vortex.Entry.Id} appeared that the test didn't start");
                    else if (Net.LocalPlayers.Any() && ModMenu.IsOpen(Presser)) Intruded("the menu opened");
                }
                if (_mustSit)
                {
                    // Out of the seat is fine when the tornado took them, a crash knocked them out or the vehicle is gone.
                    bool out_ = Presser.IsSeated != true && PlayerCatch.Picked == _satPicked && !Character().GetRagdollController().IsKnockedout()
                                && _driven && _driven.gameObject.activeInHierarchy;
                    _outFor = out_ ? _outFor + Time.deltaTime : 0f;
                    if (_outFor > 1f)
                    {
                        _mustSit = false;
                        Check($"guard: {Intruder} (or the mod put them out): the driver left the seat without being thrown", false, $"{Character().GetPlayerPosition()}");
                    }
                }
                yield return null;
            }
        }

        private void Intruded(string what)
        {
            _intruder = what;
            Check($"guard: {Intruder}", false, what);
        }

        private void Sat()
        {
            _mustSit = Presser.IsSeated == true;
            _satPicked = PlayerCatch.Picked;
            _outFor = 0f;
        }

        // Every tornado stopped and none left, before a case.
        private IEnumerator Calm(string id)
        {
            _mustSit = false;
            Engine.StopAll();
            Engine.End();
            var none = new Outcome();
            yield return Until(() => Engine.Vortexes.Count == 0, 30f, none);
            Check($"{id}: no tornado is left from before", none.Ok, $"{Engine.Vortexes.Count}");
        }

        private void Begin(TornadoPlan plan)
        {
            bool started = Engine.Start(plan, _lead);
            var own = Engine.Vortexes.FirstOrDefault(v => v.Vortex.Entry.Plan == plan);
            Check("the test's tornado starts", started && own != null);
            _mineId = own != null ? own.Vortex.Entry.Id : 0;
            _mine.Add(_mineId);
        }

        private Engine.Live Mine => Engine.Vortexes.FirstOrDefault(v => v.Vortex.Entry.Id == _mineId);
    }
}
