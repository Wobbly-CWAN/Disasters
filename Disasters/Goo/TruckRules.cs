using System;

namespace Disasters.Goo
{
    /// <summary>The numbers and sums of the plant's fire engines and workers (plan-goo-trucks 3.1, 3.2). No Unity types.</summary>
    internal static class TruckRules
    {
        /// <summary>False: no workers; the trucks come anyway.</summary>
        internal static bool Crew = true;

        /// <summary>Not const: the self-test can set them.</summary>
        internal static double TruckCap = 4, TruckLong = 9, TruckWide = 3.2, TruckFromPlayer = 20, TruckFromGoo = 1, TruckApart = 11,
            TruckMops = 3, SpotChecks = 40, SignWide = 1.6, SignHigh = 0.8, SignUp = 0.72, SignAlong = 0, CrewEach = 3, CrewCap = 18,
            CrewReach = 40, CrewPace = 1.2, CrewSolid = 1, CrewJog = 2.4;

        /// <summary>A player with goo this near wants an engine; it parks at most this far from them; one farther off than
        /// <see cref="NearFar"/> isn't theirs any more, and after this many seconds of that it leaves (plan-goo-6-bugs 2).</summary>
        internal static double NearGoo = 45, NearMost = 45, NearFar = 50, NearWait = 5;

        /// <summary>An engine a player has used goes only once nobody has been within so far of it for so long.</summary>
        internal const double TheirsFar = 150, TheirsAlone = 60;

        /// <summary>May an engine of ours be taken away? The one rule for every way but the island's end: never while
        /// somebody uses it, and one a player has used (<paramref name="theirs"/>) only once it has stood alone.</summary>
        internal static bool MayRemoveEngine(bool used, bool theirs, double aloneFor) => !used && (!theirs || aloneFor >= TheirsAlone);

        /// <summary>No engine of ours stands with fewer workers than this; so many of its crew keep by it, on goo within
        /// <see cref="KeepNear"/> of it (their feet end up within 12 m), while there is any.</summary>
        internal const int CrewLeast = 2;
        internal const double KeepNear = 10;

        internal static bool Keeps(int index) => index < CrewLeast;

        /// <summary>May an engine be made? Only one whose crew can be: something to copy, room under the limit for all of
        /// it and ground for <see cref="CrewLeast"/> by its spot. With the crews off, or no worker to be had at all:
        /// then the engines come alone.</summary>
        internal static bool MayMakeEngine(bool crews, bool template, bool alone, int have, int cap, int many, int places) =>
            !crews || alone || template && have + many <= cap && places >= CrewLeast;

        /// <summary>The borrowing of the plant's chunk for the worker's copy.</summary>
        internal enum Fetch { Idle, Ask, Keep, Wait, Back, Failed }

        internal const double FetchMost = 20, FetchAgain = 10;
        internal const int FetchTries = 2;
        /// <summary>Looks for the worker in a borrowed chunk, 0.25 s apart: a slow PC has its people a few seconds after the
        /// scene. Both tries fit in the alarm.</summary>
        internal const int FetchLooks = 48;

        /// <summary>The plant's chunk is borrowed for the worker, and kept for as long as its copies are needed: they are
        /// drawn with the plant's own meshes and materials, which go with the chunk. heldFor/backFor in seconds; spent: the
        /// copy's own tries are used up.</summary>
        internal static Fetch Fetching(bool template, bool live, bool held, bool there, bool spent, double heldFor, double backFor, int asked)
        {
            if (held) return !live || !template && (spent || heldFor >= FetchMost) ? Fetch.Back : Fetch.Wait;
            if (!live) return Fetch.Idle;
            if (template) return Fetch.Keep;
            if (there) return spent ? Fetch.Failed : Fetch.Idle;      // loaded by the game: today's path
            if (asked >= FetchTries) return Fetch.Failed;
            return asked > 0 && backFor < FetchAgain ? Fetch.Idle : Fetch.Ask;
        }

        /// <summary>A new engine is set upright if it stands more askew than this, so many times at most, once it has been
        /// still so long, or has been there <see cref="SettleLongest"/>.</summary>
        internal static double Askew = 4, Rightings = 2, SettleStill = 0.5, SettleLongest = 6;

        /// <summary>0: wait; 1: set it upright; 2: it is parked.</summary>
        internal static int Parking(double age, double stillFor, double tilt, int righted, bool mayRight)
        {
            if (age < 1 || stillFor < SettleStill && age < SettleLongest) return 0;
            return tilt > Askew && righted < Rightings && mayRight ? 1 : 2;
        }

        /// <summary>A site's spot is refused when the plane through the ground under the engine's corners leans more than this
        /// many degrees, a corner is this far off that plane, or so far over or under the spot.</summary>
        internal const double LeanMost = 6, LeanOff = 0.25, LeanStep = 0.3;

        /// <summary>The ground round a spot has a drop: one of its heights (against the spot's; NaN: nothing there) is so far
        /// under it.</summary>
        internal static bool Edge(float[] ringHeights, double drop = 1)
        {
            for (int i = 0; i < ringHeights.Length; i++)
                if (!(ringHeights[i] >= -drop)) return true;
            return false;
        }

        /// <summary>The plane through four corners' heights (front right, front left, back right, back left): its slope up
        /// the way forward and to the right, its lean in degrees, and how far each corner is off it.</summary>
        internal static double Lean(double h0, double h1, double h2, double h3, double length, double width, out double forward,
                                    out double right, out double off)
        {
            forward = (h0 + h1 - h2 - h3) / 2 / length;
            right = (h0 - h1 + h2 - h3) / 2 / width;
            off = Math.Abs(h0 - h1 - h2 + h3) / 4;
            return Math.Atan(Math.Sqrt(forward * forward + right * right)) * 180 / Math.PI;
        }

        /// <summary>The k-th angle of a search from its first way: 0, 30, -30, 60, -60, ... 180 degrees.</summary>
        internal static float Offset(int k) => ((k + 1) / 2) * 30f * (k % 2 == 1 ? 1 : -1);

        internal static void SwapRedGreen(byte[] rgba, int fromPixel, int count)
        {
            int end = Math.Min(rgba.Length / 4, fromPixel + count);
            for (int i = fromPixel; i < end; i++)
            {
                byte red = rgba[4 * i];
                rgba[4 * i] = rgba[4 * i + 1];
                rgba[4 * i + 1] = red;
            }
        }

        // Strokes on a grid 4 wide and 6 high, as x0, y0, x1, y1, ...
        private static readonly double[][] P = { new double[] { 0, 0, 0, 6, 3, 6, 4, 5, 4, 4, 3, 3, 0, 3 } },
            O = { new double[] { 1, 0, 3, 0, 4, 1, 4, 5, 3, 6, 1, 6, 0, 5, 0, 1, 1, 0 } },
            W = { new double[] { 0, 6, 1, 0, 2, 4, 3, 0, 4, 6 } },
            E = { new double[] { 4, 0, 0, 0, 0, 6, 4, 6 }, new double[] { 0, 3, 3, 3 } },
            R = { P[0], new double[] { 2, 3, 4, 0 } },
            L = { new double[] { 0, 6, 0, 0, 4, 0 } },
            A = { new double[] { 0, 0, 2, 6, 4, 0 }, new double[] { 0.8, 2, 3.2, 2 } },
            N = { new double[] { 0, 0, 0, 6, 4, 0, 4, 6 } },
            T = { new double[] { 0, 6, 4, 6 }, new double[] { 2, 6, 2, 0 } };

        private static readonly double[][][] Upper = { P, O, W, E, R }, Lower = { P, L, A, N, T };

        /// <summary>The plate: rows of a picture <paramref name="width"/> wide, y up, four bytes a pixel. Laid out for 256 by 128.</summary>
        internal static void Sign(int width, int height, int fromRow, int rows, byte[] into)
        {
            for (int y = fromRow; y < Math.Min(height, fromRow + rows); y++)
                for (int x = 0; x < width; x++)
                {
                    bool black = Black(x, y);
                    int i = 4 * (y * width + x);
                    into[i] = (byte)(black ? 0 : 255);
                    into[i + 1] = (byte)(black ? 0 : 204);
                    into[i + 2] = 0;
                    into[i + 3] = 255;
                }
        }

        internal static bool Black(double x, double y)
        {
            if (x < 6 || x >= 250 || y < 6 || y >= 122) return true;
            double dx = x - 64, dy = y - 64, r = Math.Sqrt(dx * dx + dy * dy);
            const double radius = 46;
            if (r <= 0.2 * radius) return true;
            if (r <= radius)
            {
                if (r < 0.3 * radius) return false;
                double a = (Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360;
                return Math.Abs(a - 30) <= 30 || Math.Abs(a - 150) <= 30 || Math.Abs(a - 270) <= 30;
            }
            if (x >= 132 && x < 242)
            {
                if (y >= 68 && y < 112) return Letter(Upper, x - 132, y - 68);
                if (y >= 16 && y < 60) return Letter(Lower, x - 132, y - 16);
            }
            return false;
        }

        // A place in a line of five cells of 22 px; a glyph is 15 by 40 px in the middle of its cell.
        private static bool Letter(double[][][] line, double x, double y)
        {
            int cell = (int)(x / 22);
            double px = x - cell * 22 - 3.5, py = y - 2;
            foreach (var stroke in line[cell])
                for (int i = 0; i + 3 < stroke.Length; i += 2)
                    if (Away(px, py, stroke[i] * 3.75, stroke[i + 1] * 40 / 6, stroke[i + 2] * 3.75, stroke[i + 3] * 40 / 6) <= 2.4) return true;
            return false;
        }

        private static double Away(double px, double py, double ax, double ay, double bx, double by)
        {
            double vx = bx - ax, vy = by - ay, t = ((px - ax) * vx + (py - ay) * vy) / (vx * vx + vy * vy);
            t = Math.Max(0, Math.Min(1, t));
            double dx = px - ax - t * vx, dy = py - ay - t * vy;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>The puddle to dry: one with a worker on it (<paramref name="crewedLeft"/> not negative), the one with
        /// the least left; else the old rule.</summary>
        internal static int NextToDry(bool[] parked, double[] farness, double[] crewedLeft, int count)
        {
            int best = -1;
            for (int i = 0; i < count; i++)
                if (crewedLeft[i] >= 0 && (best < 0 || crewedLeft[i] < crewedLeft[best])) best = i;
            return best >= 0 ? best : CleanRules.NextToDry(parked, farness, count);
        }

        /// <summary>How far from a puddle's middle a worker's feet stand.</summary>
        internal static double Rim(double body) => body + 0.3;

        /// <summary>A worker's resting place in the truck's frame: to the side that faces the goo, and along it.</summary>
        internal static (double Side, double Along) Post(int index, int many) => (2.6, (index - (many - 1) / 2.0) * 1.8);

        internal static bool StepOk(double from, double to) => Math.Abs(to - from) <= 0.5;

        /// <summary>Of the sideways offsets up to <paramref name="most"/> either way, the farthest from 0 that fits with
        /// every one between; ties go to the positive side; 0 if none.</summary>
        internal static int Kerb(Func<int, bool> fits, int most)
        {
            int right = 0, left = 0;
            while (right < most && fits(right + 1)) right++;
            while (left < most && fits(-left - 1)) left++;
            return right >= left ? right : -left;
        }
    }
}
