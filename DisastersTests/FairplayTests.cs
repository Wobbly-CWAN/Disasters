using System;
using System.Collections.Generic;
using Disasters;
using Disasters.Water;

/// <summary>A refused knockout (held limp instead) and no drive in water, B880 and up.</summary>
internal static class FairplayTests
{
    private const double Dt = 0.02;

    internal static void Run(Action<string, bool, string> check)
    {
        Limp(check);
        Stall(check);
    }

    // Steps until it says something else than Hold, at most 30 s; the seconds taken and what it said.
    private static (double Seconds, LimpDo Do) After(LimpRules rules, PlayerState state, PlayerFacts f, Func<double, bool> down, double from = 0)
    {
        for (double t = 0; t <= 30; t += Dt)
        {
            var what = rules.Step(state, f, false, down(t), from + t);
            if (what != LimpDo.Hold) return (t, what);
        }
        return (30, LimpDo.Hold);
    }

    private static void Limp(Action<string, bool, string> check)
    {
        var f = new PlayerFacts { KnockedOut = true };
        var lifted = After(new LimpRules(), PlayerState.Lifted, f, _ => true);
        check("B880 held limp all the while a tornado has them, on the ground or not", lifted.Do == LimpDo.Hold, $"{lifted.Do} at {lifted.Seconds:F2} s");
        var lands = After(new LimpRules(), PlayerState.Thrown, f, t => t >= 3);
        check("B881 thrown: held in the air, up within 1.5 s of being down", lands.Do == LimpDo.Rise && lands.Seconds >= 3 && lands.Seconds <= 4.5,
              $"{lands.Do} at {lands.Seconds:F2} s");
        var atOnce = After(new LimpRules(), PlayerState.Thrown, f, _ => true);
        check("B882 ground under them at the throw doesn't count: the throw moves them first",
              atOnce.Seconds >= LimpRules.Soonest + LimpRules.Settle - 2 * Dt && atOnce.Seconds <= 1.5, $"{atOnce.Seconds:F2} s");
        var bounces = After(new LimpRules(), PlayerState.Thrown, f, t => t >= 2 && (t >= 3 || (int)(t / 0.1) % 2 == 0));
        check("B883 a bounce doesn't get them up", bounces.Seconds >= 3, $"{bounces.Seconds:F2} s");
        var never = After(new LimpRules(), PlayerState.Thrown, f, _ => false);
        check("B884 never down: up after 20 s all the same, nobody stays limp", never.Do == LimpDo.Rise && Math.Abs(never.Seconds - LimpRules.Latest) < 0.1,
              $"{never.Do} at {never.Seconds:F2} s");
        var seated = f;
        seated.Seated = true;
        var scene = f;
        scene.InCutscene = true;
        var claimed = f;
        claimed.Claimed = true;
        var dead = f;
        dead.Dead = true;
        LimpDo Once(PlayerFacts facts, bool knocked) => new LimpRules().Step(PlayerState.Free, facts, knocked, false, 0);
        check("B885 up at once in a seat, a cutscene or another mod's hold; the game's knockout or death takes over",
              Once(seated, false) == LimpDo.Rise && Once(scene, false) == LimpDo.Rise && Once(claimed, false) == LimpDo.Rise
              && Once(dead, false) == LimpDo.Forget && Once(f, true) == LimpDo.Forget
              && new LimpRules().Step(PlayerState.Lifted, f, true, false, 0) == LimpDo.Forget, "");
        var again = new LimpRules();
        After(again, PlayerState.Thrown, f, _ => false);
        again.Step(PlayerState.Lifted, f, false, false, 40);
        var second = After(again, PlayerState.Thrown, f, _ => false, 40);
        check("B886 picked up again: the 20 s count from the last throw", Math.Abs(second.Seconds - LimpRules.Latest) < 0.1, $"{second.Seconds:F2} s");
        check("B887 down is: afloat, lying still, or ground under them and no longer rising or dropping fast",
              LimpRules.Down(true, false, 9, 20) && LimpRules.Down(false, false, 0, 0.2) && LimpRules.Down(false, true, -1, 5)
              && !LimpRules.Down(false, true, -12, 12) && !LimpRules.Down(false, true, 5, 9) && !LimpRules.Down(false, false, -1, 5), "");
    }

    // The seconds until the clock says something else, at most 5.
    private static double Turns(StallRules clock, Func<double, bool> wet)
    {
        bool was = clock.Stalled;
        for (int step = 1; step <= 250; step++)
            if (clock.Step(wet(step * Dt), Dt) != was) return step * Dt;
        return double.PositiveInfinity;
    }

    private static void Stall(Action<string, bool, string> check)
    {
        check("B890 under: the water over the middle of the body, wheels on the bed or not",
              StallRules.Wet(2, 1.5, 0.5, true, false, false) && StallRules.Wet(2, 1.5, 0.5, false, false, false), "");
        check("B891 knee-deep on its wheels drives on, floating carried or not",
              !StallRules.Wet(1, 1.5, 0.5, true, false, false) && !StallRules.Wet(1, 1.5, 0.5, true, true, false), "");
        check("B892 afloat: off the ground with the water at it; a jump over water or land is not",
              StallRules.Wet(1, 1.5, 0.5, false, false, false) && StallRules.Wet(0.4, 1.5, 0.5, false, true, false) && !StallRules.Wet(0, 5, 4, false, false, false), "");
        check("B893 half a box's height, upright, on its side and upside down",
              Math.Abs(StallRules.Reach(0, 1, 0) - 1) < 1e-9 && Math.Abs(StallRules.Reach(-2, 0, 0) - 2) < 1e-9 && Math.Abs(StallRules.Reach(0, -1, 0) - 1) < 1e-9, "");
        var clock = new StallRules();
        double off = Turns(clock, _ => true), on = Turns(clock, _ => false);
        check("B894 off after 0.3 s wet, on again after 0.5 s dry", Math.Abs(off - 0.3) < 1e-9 && Math.Abs(on - 0.5) < 1e-9, $"off {off:F2} s, on {on:F2} s");
        var waves = new StallRules();
        double splash = Turns(waves, t => (int)(t / 0.2) % 2 == 0);
        Turns(waves, _ => true);
        double bobbing = Turns(waves, t => (int)(t / 0.4) % 2 == 0);
        check("B895 waves in and out: no flicker either way", double.IsPositiveInfinity(splash) && double.IsPositiveInfinity(bobbing),
              $"{splash:F2} s, {bobbing:F2} s");
        check("B896 a helicopter with the water below the middle of its body keeps its rotor", !StallRules.WetRotor(1, 1.5, false, false), "");
        check("B897 a helicopter with the water over the middle of its body loses it", StallRules.WetRotor(2, 1.5, false, false), "");
        check("B898 inside a water mask and not carried it keeps it", !StallRules.WetRotor(2, 1.5, false, true), "");
        check("B899 masked but carried by our floating, the water over its middle: it loses it", StallRules.WetRotor(2, 1.5, true, true), "");
    }
}
