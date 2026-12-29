using System;
using System.Threading;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Weather
{
    /// <summary>All that the rest of the mod asks of the weather. Only what is used today.</summary>
    internal static partial class ModSea
    {
        /// <summary>The storm sea's group on the mod's "All worlds" page.</summary>
        internal static void Page(SettingsPage page) => TuningConfig.Page(page);

        /// <summary>The storm has pushed the fog of the camera being drawn: nobody else shortens it now.</summary>
        internal static bool FogPushed => WaveView.FogPushed;

        /// <summary>Another wind is blowing, 0 to 1: the storm's gives way. Every frame while it does.</summary>
        internal static void OtherWind(float share) => StormSound.OtherWind(share);

        /// <summary>The water's height in the world at a place and at a <c>Time.fixedTime</c>, as the boats have it; the
        /// game's flat level where there are no waves.</summary>
        internal static double Height(double x, double z, double t) => Sea.Met(x, z, t, Sea.Waves);

        /// <summary>A storm's waves whatever the weather, 0 to 2; null for the weather's own.</summary>
        internal static void Ask(double? strength) => Sea.Ask(strength);

        /// <summary>The storm in the sky is the caller's own and no longer moves the sea; over 0 seconds: it calms in that
        /// time.</summary>
        internal static void Settle(bool ignoreWeather, double seconds) => Sea.Settle(ignoreWeather, seconds);

        /// <summary>A surge's side for a seed, between 150 and 240 degrees.</summary>
        internal static double SurgeSide(uint seed) => Weather.Surge.Side(seed);

        /// <summary>Orders a surge from a side (degrees, 0 from the north) with its water up to <paramref name="top"/>: its
        /// maps are made on a worker. Any other goes. See <see cref="SurgeReady"/>.</summary>
        internal static void Surge(double from, double top, double sea, double land)
        {
            int order = Sea.SurgeOrder();
            // Without the bed map it never gets ready.
            if (SeaDepth.Error != null) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { Sea.SurgeBuild(order, from, top, sea, land); }
                catch (Exception e) { WeatherModule.Write.LogError($"waves: no surge: {e}"); }
            });
        }

        /// <summary>The ordered surge's maps are made, and it hasn't ended.</summary>
        internal static bool SurgeReady => Sea.Built != null;

        /// <summary>The surge's seconds since its launch, under 0 before it, and how fast they run; each physics step. The
        /// front, and all that rides it, is where this says.</summary>
        internal static void SurgeTime(double t, double pace) => Sea.SurgeTime(t, pace, Sea.StepTime);

        /// <summary>Ends the surge's water over these seconds; 0 at once, for <see cref="Level"/> to stand in its place, the
        /// storm's waves coming back over 20 s. <see cref="Lower"/> ends all of it at once.</summary>
        internal static void SurgeEnd(double seconds) => Sea.SurgeEnd(seconds);

        /// <summary>A surge is ordered or its water is still there.</summary>
        internal static bool SurgeLive => Sea.SurgeLive;

        /// <summary>Whether a surge's front has passed a place, as of this physics step.</summary>
        internal static bool SurgePassed(double x, double z) => Sea.SurgePassed(x, z, Sea.StepTime);

        /// <summary>The front's speeds of the surge at hand, for the log.</summary>
        internal static string SurgeSpeeds =>
            Sea.Built == null ? "no surge" : $"{Sea.Built.Map.Open:F0} m/s at sea, {Sea.Built.Map.Land:F0} m/s on land";

        /// <summary>When the front reaches the city's shore, or where its water never does, the first shore; seconds since
        /// the launch. NaN until ready.</summary>
        internal static double SurgeShore => Sea.Built?.Shore ?? double.NaN;

        /// <summary>When the front has reached 99 % of the land under its top; NaN until ready.</summary>
        internal static double SurgeCovered => Sea.Built?.Covered ?? double.NaN;

        /// <summary>The surface at a place without the storm's waves, as of this physics step: <see cref="Level"/> and a
        /// surge's lift.</summary>
        internal static double LevelAt(double x, double z) => Sea.LevelAt(x, z, Sea.StepTime);

        /// <summary>The whole sea to this height, -1.5 to 225; in the physics step. False if the game's sea tiles aren't there.
        /// </summary>
        internal static bool Raise(double level) => RaisedSea.Raise(level);

        /// <summary>To the game's flat sea at once; safe twice.</summary>
        internal static void Lower() => RaisedSea.Lower();

        /// <summary>Between the first <see cref="Raise"/> and <see cref="Lower"/>.</summary>
        internal static bool Raised => RaisedSea.Up;

        /// <summary>The sea's level now, waves aside.</summary>
        internal static double Level => Sea.Level;

        /// <summary><see cref="LevelAt"/> plus the wave at a place, as of this physics step.</summary>
        internal static double Surface(double x, double z) => Sea.Surface(x, z, Sea.StepTime);

        /// <summary>Metres from <see cref="LevelAt"/> down to the bed; 0 where it is dry.</summary>
        internal static double Depth(double x, double z) => Sea.Depth(x, z);

        /// <summary>The same from what lies on the ground, road and all: 0 on a street that is still dry.</summary>
        internal static double Water(double x, double z) => Math.Max(0, Sea.Depth(x, z) - SeaDepth.Paving(x, z));

        /// <summary>The speed of the waves' water at the surface.</summary>
        internal static V3 Flow(double x, double z)
        {
            Sea.At(x, z, Sea.StepTime, null, out var water);
            return BoatRules.Flow(water, 0, WaveField.Shape.Height, WaveField.Shape.CrestSpeed, 0);
        }

        /// <summary>The water turns at a place: calmer, with a ring round a dent (<see cref="Stirs"/>). Places 0 to 3, in each
        /// physics step; no strength takes one away.</summary>
        internal static void Stir(int place, double x, double z, double radius, double strength, double spin) =>
            Stirs.Set(place, x, z, radius, strength, spin);

        /// <summary>No place is stirred any more; safe twice.</summary>
        internal static void Still() => Stirs.Clear();

        /// <summary>One question to the sea at a place, as of this physics step.</summary>
        /// <param name="y">The body's middle, for the flow's fading with depth.</param>
        internal static Meeting Meet(double x, double y, double z, double speedZ)
        {
            Sea.At(x, z, Sea.StepTime, null, out var water);
            double surface = Sea.Level + water.Y;
            return new Meeting
            {
                Surface = surface, Gx = water.Gx, Gz = water.Gz, Uy = water.Uy,
                Flow = BoatRules.Flow(water, surface - y, WaveField.Shape.Height, WaveField.Shape.CrestSpeed, speedZ),
            };
        }

        /// <summary>The colliders within a sphere, into <paramref name="into"/>; how many. As the sea's own things are looked
        /// for, on every game version.</summary>
        internal static int Within(Vector3 at, float radius, Collider[] into, int mask) =>
            SeaTouch.Sphere(at, radius, into, mask, QueryTriggerInteraction.Ignore);

        /// <summary>The bed's height at a place.</summary>
        internal static double Bed(double x, double z) => SeaDepth.Bed(x, z);

        /// <summary>Metres of road or square over the bed.</summary>
        internal static double Paving(double x, double z) => SeaDepth.Paving(x, z);

        /// <summary>How much of a place is under a roof, 0 to 1, and the roof's top there, y.</summary>
        internal static void House(double x, double z, out double share, out double top) => SeaDepth.House(x, z, out share, out top);

        /// <summary>1 over today's sea, down to 0.25 from 150 m inland of its shore.</summary>
        internal static double Open(double x, double z) => SeaDepth.Open(x, z);

        /// <summary>A current besides the waves' own water, which carries swimmers too; null for none.</summary>
        internal static Current Drift
        {
            get => Sea.Drift;
            set => Sea.Drift = value;
        }

        /// <summary>How easily a surge's front rolls boats over; 0: they are laid flat.</summary>
        internal static double Roll
        {
            set => Tuning.SurgeRoll = value;
        }

        /// <summary>How strongly a surge's water pulls everything along; 1 as designed.</summary>
        internal static double CurrentStrength
        {
            set => Tuning.SurgeCurrent = value;
        }

        /// <summary>The current also takes boats and heavy things along.</summary>
        internal static bool Sweeps
        {
            get => Sea.Sweeps;
            set => Sea.Sweeps = value;
        }

        /// <summary>Turns a parked vehicle's colliders on.</summary>
        internal static void WakeNear(PlayerVehicle vehicle) => VehicleWake.WakeNear(vehicle);

        /// <summary>The waves' hold of the vehicle goes.</summary>
        internal static void LetGo(PlayerVehicle vehicle) => WaveBoats.LetGo(vehicle);

        /// <summary>A mission or a shop holds the vehicle still.</summary>
        internal static bool Locked(PlayerVehicle vehicle) => VehicleWake.Locked(vehicle);

        /// <summary>0 to 1, how much of a swimmer's lift is left; null for all of it.</summary>
        internal static Func<PlayerCharacter, double> Swim
        {
            get => Sea.Swim;
            set => Sea.Swim = value;
        }

        /// <summary>0 to 1, how tired a swimmer's strokes look; null for not at all.</summary>
        internal static Func<PlayerCharacter, double> Weary { get; set; }

        /// <summary>The sea carries this player now.</summary>
        internal static bool Swims(ModPlayer player) => SeaPeople.Floats(player);

        /// <summary>Where the raised sea leaves the world dry; null for nowhere.</summary>
        internal static Func<Vector3, bool> Dry
        {
            get => Sea.Dry;
            set => Sea.Dry = value;
        }

        /// <summary>The sea tile with the trigger box, while the sea is raised.</summary>
        internal static global::Water Middle => RaisedSea.Middle;

        /// <summary>One of the game's sea tiles, while the sea is raised.</summary>
        internal static bool IsTile(global::Water water) => RaisedSea.IsTile(water);

        /// <summary>The waves stopped after an error in this world, and nobody floats any more.</summary>
        internal static bool Failed => Sea.Failed;

        /// <summary>The height of the storm's waves now.</summary>
        internal static double WaveHeight => Sea.Height;

        /// <summary>What the sea's parts have taken of the main thread since the game started, in Stopwatch ticks.</summary>
        internal static long CostEver(int slot) => SeaCost.EverOf(slot);
        internal static int CostSlots => System.Enum.GetValues(typeof(SeaCost.Slot)).Length;
        internal static string CostName(int slot) => ((SeaCost.Slot)slot).ToString();

        /// <summary>The map of the bed is there.</summary>
        internal static bool Mapped => SeaDepth.Error == null;
    }
}
