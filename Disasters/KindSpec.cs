using System;

namespace Disasters
{
    /// <summary>Stored and sent as a byte: never renumber.</summary>
    internal enum TornadoKind : byte { Normal = 0, Super = 1 }

    /// <summary>Whether a tornado is a supertornado. Its own random stream, so it changes nothing else about a seed.</summary>
    internal static class KindRoll
    {
        internal const double RandomEventChance = 0.08;

        internal static TornadoKind Pick(uint seed, double chance) =>
            new Rng(seed ^ 0x2f6e2b1).Next01() < chance ? TornadoKind.Super : TornadoKind.Normal;
    }

    /// <summary>The numbers that make one kind of tornado: size, life, speed and distances. Metres, seconds, degrees.
    /// "Random" is one that comes by itself.</summary>
    internal sealed class KindSpec
    {
        internal static readonly KindSpec Normal = new KindSpec();

        internal static readonly KindSpec Super = new KindSpec
        {
            HeightMin = 360, HeightRange = 160, HeightPower = 1.5, Slim = 0.84, Stretch = 1.55,
            Buildup = 90,
            StartMinRandom = 480, StartMaxRandom = 600, StartMinSummoned = 420, StartMaxSummoned = 500, StartPerHeight = 0.95,
            SpeedMinRandom = 6, SpeedMaxRandom = 7.5, SpeedMinSummoned = 6.5, SpeedMaxSummoned = 7.8,
            ArrivalMin = 0, ArrivalMax = 0,
            StayMin = 330, StayMax = 460, LeaveAfter = 0.92, Dissipation = 90, DissipationRandom = 90, GrowthOfArrival = 0.5,
            DirectShare = 0.30, NearShare = 0.50,
            DirectMissMax = 0.08, NearMissMin = 0.16, NearMissMax = 0.4, CloseMissMin = 0.4, CloseMissMax = 0.6,
            SummonMissMaxOfHeight = 0.6,
            BendRadius = 400, SummonApproachRadius = 400, PullFactor = 0.70, InnerFactor = 0.30, FullWidth = 1.05,
            FunnelStartX = 0.60, GrowWidthFrom = 0.2, CloudUntilX = 0.5, BuildupWind = 0.7, EndScale = 1.6,
            RetargetMin = 380, RetargetMinSummoned = 340, RetargetMax = 850,
            PlayerClearRandom = 380, PlayerClearSummoned = 340,
        };

        internal static KindSpec Of(TornadoKind kind) => kind == TornadoKind.Super ? Super : Normal;

        // Peak size: HeightMin + HeightRange * u^HeightPower. Its reach, strength, width, throws and distances follow this.
        internal double HeightMin = 80, HeightRange = 100, HeightPower = 1.3, Slim = 0.82;
        /// <summary>How tall it stands for its size: for the eye, and for aircraft. Nothing else follows it.</summary>
        internal double Stretch = 1.8;
        /// <summary>How much wider its cloud is, and how much bigger the puffs of it, or it would sit on a tall one like a cap.</summary>
        internal double CloudWider = 1.3, PuffsBigger = 1.1;
        /// <summary>Seconds it takes to form, however it was started.</summary>
        internal double Buildup = 60;

        // The start's distance from the target, and the speed.
        internal double StartMinRandom = 170, StartMaxRandom = 300, StartMinSummoned = 110, StartMaxSummoned = 200;
        internal double SpeedMinRandom = 3.5, SpeedMaxRandom = 5.5, SpeedMinSummoned = 3.5, SpeedMaxSummoned = 5;
        internal double StartPerHeight = 1.1;
        internal double SummonYaw = 180;

        // A random one's arrival age is kept in this range; 0 and 0: it is just the distance over the speed.
        internal double ArrivalMin = 40, ArrivalMax = 60;

        // Life. It stays this long after touchdown, watched or not; from then on it dies once nobody sees it (Sight). Its path
        // leads off the map after LeaveAfter times that, where it dies watched or not. A supertornado is seen from nearly
        // everywhere, so its way out comes first.
        internal double StayMin = 230, StayMax = 390, LeaveAfter = 1.5;
        internal double Dissipation = 60, DissipationRandom = 80;
        /// <summary>It never stays longer than this after its pass, wherever it is.</summary>
        internal const double StayMost = 900;

        // Growth is over by this share of the arrival age, so it arrives at full size.
        internal double GrowthOfArrival = 0.8;

        // How far it passes from its player: a share of the seeds each, in peak heights.
        internal double DirectShare = 0.30, NearShare = 0.45;
        internal double DirectMissMax = 0.12, NearMissMin = 0.20, NearMissMax = 0.57, CloseMissMin = 0.57, CloseMissMax = 0.98;
        internal double SummonMissMaxOfHeight = 0.57, SummonMissMaxOfStart = 0.4;

        // The path's tightest bends, as radii: in general, and a summoned one's before it reaches its player.
        internal double BendRadius = 150, SummonApproachRadius = 150;

        // Where a player on foot is dragged and lifted, in heights: the same as Catch's player row.
        internal double PullFactor = 1.5, InnerFactor = 0.50;

        // The curves.
        internal double FullWidth = 0.82, FunnelStartX = 0.60, GrowWidthFrom, CloudUntilX = 0.5, BuildupWind = 0.6, EndScale = 1;

        // How far a player may be from the start to be aimed at again at touchdown.
        internal double RetargetMin, RetargetMinSummoned, RetargetMax = 500;

        // How far the start must be from every living player.
        internal double PlayerClearRandom, PlayerClearSummoned;
    }
}
