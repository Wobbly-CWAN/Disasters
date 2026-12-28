using System;

namespace Disasters.Weather
{
    internal enum BodyPart { Head, Chest, Hip, UpperLeg, LowerLeg, Arm }

    /// <summary>What the sea does to a person in it, without the game: buoyancy and drag on each part of the body, the stick's
    /// share of swimming, the dry box of a boat and waking up while afloat. The game has none of it, people sink.</summary>
    internal static class PeopleRules
    {
        /// <summary>The lift of a part that is wholly under, in gravities.</summary>
        internal const double Lift = 1.35;
        // 1/s; g. Up is the net: a part's push may be its own weight more, as in the simulation the numbers are from.
        internal const double Drag = 4;
        private const double Sideways = 0.5;
        internal const double Up = 1.5;
        /// <summary><see cref="Up"/> while a surge's front passes, so that nobody is left deep under.</summary>
        internal const double UpInFront = 3;
        /// <summary>The same over the open sea, where the front is higher and faster and there is no ceiling to hit.</summary>
        internal const double UpInFrontSea = 5;

        /// <summary>1/s: the drag up and down, and what it takes more off a person who rises over <see cref="PopMost"/> m/s
        /// faster than the water, while a front passes over the open sea. Its surface stops rising within half a second at the
        /// crest: with the usual drag they fly out of it and dive deep where they come down.</summary>
        internal const double HoldInFrontSea = 12;
        private const double PopDrag = 12, PopMost = 2;

        /// <summary>Whether the ground is the open sea's bed: no ceiling to hit there.</summary>
        internal static bool AtSea(double ground) => ground < 3.5;

        /// <summary>The drag up and down, 1/s.</summary>
        internal static double Hold(bool front, double ground) => front && AtSea(ground) ? HoldInFrontSea : Drag;

        /// <summary>How much faster than the water, m/s, a surge brings up somebody this deep once its front is past.</summary>
        internal static double Surfaces(bool front, double ground, double under) =>
            !front && AtSea(ground) ? BoatRules.Clamp(0.5 * (under - 1), 0, 4) : 0;

        /// <summary>The most the water lifts, in g: <paramref name="front"/> while a surge's front passes.</summary>
        internal static double Most(bool front, double ground) => !front ? Up : AtSea(ground) ? UpInFrontSea : UpInFront;
        /// <summary>The stick's part of walking speed that the water takes back.</summary>
        private const double Slowed = 0.6;
        /// <summary>A boat's dry box reaches this far over the hull's highest point.</summary>
        internal const double OverHull = 2.5;

        /// <summary>Half a part's height, metres, from the game's colliders.</summary>
        internal static double HalfHeight(BodyPart part) =>
            part == BodyPart.Head ? 0.48 : part == BodyPart.Chest ? 0.19 : part == BodyPart.Hip ? 0.30
            : part == BodyPart.UpperLeg ? 0.18 : part == BodyPart.LowerLeg ? 0.14 : 0.11;

        /// <summary>Which part is which, from what each is jointed to: of the two kinds jointed to the hip the chest carries more
        /// than one other part, a thigh carries the lower leg only. What is left over is an arm.</summary>
        /// <param name="joinedTo">For every part the one its joint holds on to, or -1.</param>
        internal static BodyPart[] Parts(int[] joinedTo, int head, int hip)
        {
            var carries = new int[joinedTo.Length];
            foreach (int to in joinedTo)
                if (to >= 0) carries[to]++;
            var parts = new BodyPart[joinedTo.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                int to = joinedTo[i];
                parts[i] = i == head ? BodyPart.Head : i == hip ? BodyPart.Hip
                    : to < 0 ? BodyPart.Arm
                    : to == hip ? (carries[i] > 1 ? BodyPart.Chest : BodyPart.UpperLeg)
                    : joinedTo[to] == hip && carries[to] == 1 ? BodyPart.LowerLeg : BodyPart.Arm;
            }
            return parts;
        }

        /// <summary>The fastest a surge's water takes a person sideways, m/s.</summary>
        internal const double FlowMost = 21;

        /// <summary>The water's speed as a person meets it in a surge: at most <see cref="FlowMost"/> sideways.</summary>
        internal static V3 Capped(V3 flow)
        {
            var flat = flow.Flat.Clamped(FlowMost);
            return new V3(flat.X, flow.Y, flat.Z);
        }

        /// <summary>How much of a part is under the surface, 0 to 1.</summary>
        internal static double Share(double surface, double y, double half) => BoatRules.Clamp((surface - (y - half)) / (2 * half), 0, 1);

        /// <summary>One part's acceleration, gravity aside: its lift, and the drag toward the water's speed.</summary>
        /// <param name="flow">The water's speed sideways, <see cref="BoatRules.Flow"/>.</param>
        /// <param name="rise">The water's speed up, as the part meets it: <see cref="Rise"/>.</param>
        /// <param name="hold">The drag up and down: <see cref="Hold"/>.</param>
        internal static V3 Push(double share, V3 flow, double rise, V3 speed, double gravity, double most = Up, double hold = Drag)
        {
            var side = (new V3(flow.X - speed.X, 0, flow.Z - speed.Z) * (Drag * share)).Clamped(Sideways * gravity);
            double up = gravity * Lift * share + hold * share * (rise - speed.Y);
            if (hold > Drag) up -= PopDrag * share * Math.Max(0, speed.Y - rise - PopMost);
            return new V3(side.X, Math.Min(up, (most + 1) * gravity), side.Z);
        }

        /// <summary>The surface's speed up under something that moves over it: with the person's own speed along the slope, or a
        /// wave's front would pull them under.</summary>
        internal static double Rise(in WavePoint water, V3 speed) => water.Uy + speed.X * water.Gx + speed.Z * water.Gz;

        /// <summary>What to add to the hip's speed while the stick is held. The game sets it to walking speed, in water too; with
        /// this a person wholly under swims at 40 % of it against the water.</summary>
        /// <param name="share">The mean share under of all parts.</param>
        /// <param name="stick">The speed the game gives the stick.</param>
        internal static V3 Stroke(double share, V3 flow, V3 stick) => (flow.Flat - stick.Flat * Slowed) * share;

        /// <summary>A leaning swimmer's hip points down and ahead, and the game moves them along it: what to add to the hip's
        /// speed so that they are as fast as upright.</summary>
        /// <param name="flat">The stick along the hip's forward and right laid flat.</param>
        /// <param name="led">The same along them as they are.</param>
        /// <param name="speed">The game's speed multiplier.</param>
        internal static V3 Upright(V3 flat, V3 led, double speed) => (flat.Flat - led.Flat) * speed;

        /// <summary>The speed a limb meets the water with while the pose moves it: the swimmer's mean, by the pose's weight,
        /// or arms and legs would row them along.</summary>
        internal static V3 Limb(V3 own, V3 mean, double weight) => own + (mean - own) * weight;

        /// <summary>Whether a place in a boat's own space is within the box no water gets into.</summary>
        /// <param name="low">The hull's lowest corner.</param>
        /// <param name="high">The other, at the hull's highest point.</param>
        internal static bool Within(V3 p, V3 low, V3 high) =>
            p.X >= low.X && p.X <= high.X && p.Z >= low.Z && p.Z <= high.Z && p.Y >= low.Y && p.Y <= high.Y + OverHull;

        /// <summary>Lying or standing in a boat. Afloat wins: beside a tapered bow or stern a swimmer is inside the box too.</summary>
        /// <param name="swimmer">The waves hold them afloat.</param>
        internal static bool OnDeck(bool swimmer, V3 p, V3 low, V3 high) => !swimmer && Within(p, low, high);

        /// <summary>Metres from a place in a boat's own space to the hull's box, 0 inside it.</summary>
        internal static double OffHull(V3 at, V3 low, V3 high)
        {
            double x = at.X - BoatRules.Clamp(at.X, low.X, high.X), y = at.Y - BoatRules.Clamp(at.Y, low.Y, high.Y),
                   z = at.Z - BoatRules.Clamp(at.Z, low.Z, high.Z);
            return Math.Sqrt(x * x + y * y + z * z);
        }

        /// <summary>A dead body on its way to the surface, or following it.</summary>
        internal static double Follow(double y, double surface, double rising, double seconds)
        {
            double most = (2 + Math.Abs(rising)) * seconds;
            return y + BoatRules.Clamp(surface - y, -most, most);
        }
    }

    /// <summary>A knocked-out swimmer could never wake: the game asks for the jump button and ground or stillness. The time
    /// drains while they are out of the water and doesn't start over, big waves toss a body clear of it again and again.</summary>
    internal struct Waking
    {
        internal const double Afloat = 0.3, After = 4, Holding = 8, Again = 2;
        internal double For { get; private set; }

        /// <summary>Whether to wake them now.</summary>
        /// <param name="deck">Lying in a boat that rides our waves.</param>
        /// <param name="holding">A hand holds something.</param>
        internal bool Step(double seconds, bool down, double share, bool deck, bool holding, bool dead, bool locked)
        {
            if (!down || dead) { For = 0; return false; }
            if (locked) return false;
            For = share > Afloat || deck ? For + seconds : Math.Max(0, For - 0.5 * seconds);
            if (For < (holding ? Holding : After)) return false;
            For -= Again;       // still down after this: tried again in 2 s
            return true;
        }
    }
}
