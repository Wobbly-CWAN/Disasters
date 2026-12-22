namespace Disasters
{
    /// <summary>The numbers that make one sort of tornado: size, life, speed and distances. Metres, seconds, degrees.
    /// A supertornado is another instance.</summary>
    internal sealed class TornadoKind
    {
        internal static readonly TornadoKind Normal = new TornadoKind();

        // Peak height: MinHeight + HeightRange * u^HeightExponent.
        internal double MinHeight = 25, HeightRange = 45, HeightExponent = 1.3;

        // One that comes by itself. It starts StartMin to StartMax from its player and arrives after touchdown.
        internal double Buildup = 20, LifeMin = 100, LifeMax = 150;
        internal double GrowthFraction = 0.30, DissipationFraction = 0.30;
        internal double StartMin = 120, StartMax = 250, ArrivalMin = 30, ArrivalMax = 50;
        internal double SpeedMin = 3.5, SpeedMax = 5.5;

        // A summoned one. It lives for the arrival age plus SummonAfter.
        internal double SummonBuildup = 10, SummonAfterMin = 50, SummonAfterMax = 80, SummonDissipation = 22;
        internal double SummonStartMin = 70, SummonStartMax = 110, SummonYaw = 20;
        internal double SummonSpeedMin = 3.5, SummonSpeedMax = 5;
        internal double SummonMissMaxOfHeight = 0.7, SummonMissMaxOfStart = 0.4;

        // Growth is over by this share of the arrival age, so it arrives at full size.
        internal double GrowthOfArrival = 0.8;

        // How far it passes from its player: a share of the seeds each, in peak heights.
        internal double DirectShare = 0.30, NearShare = 0.45;
        internal double DirectMissMax = 0.15, NearMissMin = 0.25, NearMissMax = 0.7, CloseMissMax = 1.2;

        // The path's tightest bend, as a radius, and the farthest a player may be from the start to be aimed at again.
        internal double BendRadius = 150, SummonApproachRadius = 400, MaxReAim = 400;
    }
}
