using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>A coarse map of the island, for where its terrain isn't loaded: how high the land is, and where the sea is
    /// outside the map. One point every 50 m from -1500 to 1500, x by x. Everything past it is outside.</summary>
    internal static class Island
    {
        private const int Side = 61;
        private const double Spacing = 50, Least = -1500;
        private const byte Outer = 255;   // 0 is sea among the land, else 1 + half the height over the sea

        // Outside is 200 m past the coast, with bays and channels counted as land.
        private const string Packed =
            "//////////////////////////////////////////8AAAAA////////AAAAAP///////////////////////////////////////////////////////////wAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAP///////////////////////////////////////wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA////////" +
            "/////////////////////////////wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAP////8AAAAAAP///////////////////////wAAAAAAAAAAABwe" +
            "FA8PAAAAAAAAAAAAAAAABgkKDggAAAD///8AAAAAAAAA/////////////////////wAAAAAAABMXGRoeHh4aGRkVCQAABAwSDAwJFBgbGxsQAAAA////AAAAAAAA" +
            "AP////////////////////8AAAAAFhkZGhoZHB4cGhoaGhkRAAscGhoaGRsbHh4ZCQAAAP///wAAAAEAAAD/////////////////////AAAAABkXGRoaGhweHBob" +
            "HBoZFAAIGhoaGhobHiEhGAAAAAD///8AAAAAAAAA////////////////////AAAAABUZGRoaGhocHhwaGxwaGhAAFhkaGhoaHCIiJSUHAAAA////AAAAAAAAAP//" +
            "////////////////AAAAAAAQGRkZGRkZGx4cGhkZGRkAAAAZGRoaGhwpKCgoDAAAAP////8AAAAAAP//////////////////AAAAAAAAABAJCxkZGRoeGxoZGRka" +
            "AAAAGRoaHB4hKigqLA8AAAD///////////////////8AAAAAAAAAAAAAAAAAAAAAAAAAAA4WGBkZGRkZAAAAABUlIiIjJCkqLSwMAAAA//////////////////8A" +
            "AAAAAAAAAAAAAAAKDQ4ADBkSAAAAAAAAAAAAABwoAAAUIyIjIicqKzQvFgAAAP//////////////////AAAAAAAAAAAAAAAIICAgFBsbHQ8NDQkAAAAAACMmKywu" +
            "NjohKCorLTE2MRcAAAAA/////////////////wAAAAADAwMDAwMDByAgICAgHg0HBw4ZHiEAACEoKy82Nzo7PTc1NC4wNzUNAAAAAAD///////////////8AAAAD" +
            "AwMDAwMDAwMgICAgIB4PCQkhLS0rJCIkLC84OTo6PEI5OTc1MjYzAAAAAAAAAP//////////////AAAAAAMDAwMDAwMDICAgIB8fHh0fLS0tLSUkJy82OTtAOj1C" +
            "PjQ1NTU6KAAAAAAAAAD//////////////wAAAAAAAAAAAwMDAxoZGRkaHR8hJy8tLS8oFCg2VFhKSUhBQks5Oz08OgoAAAAAAAAA//////////////8AAAAAAAAA" +
            "AAMDAwcYGBgYFRwfISQqLS4tKAAoVFZYV09NTEhIQDw9Ng8AAAAAAQEAAP//////////////AAAAAwMDAwMDAwMRFBYXFxgVGxwiJyssKigANVhVVFVXT0xLSURB" +
            "Px8AAAUFAQcBAAD//////////////wAAAAMDAwMDAwMRERMVFhYXFx4eGyIqKikpKShOXV1eXGdpTExHQ0EcAAADAQEHAQAA//////////////8AAAAAAAAAAwMD" +
            "ERERFBUUFRYeHhccJiYlKSkAJ09kZmhrbXB+Y0A+MxAAAAEBAQEAAP//////////////AAAAAAAAAAADAxERERETEhMSHh4YFxslISknAAxFbWhsamxwjmg+OjkS" +
            "AAAIEAMAAAD//////////////wAAAAAAAAAAAwMRERERERAQERIbGBcZGxwmKBsHHm5nbmptcZZ4Pjg5EgAAAAAAAAAA/////////////////wAAAAAAAAMDERER" +
            "EREQEREQERQUExYbHyQVAA5WcHFwb4iXfj47ORMAAAAAAAAAAP//////////////////AAAAAAADAxERERERERERERERExETFxgaCAAAF3J0dHWXqm49PDcPAAAA" +
            "AAAAAP////////////////////8AAAAAAwMREREREREREREREQcGEhYWFQAAACd2d3Z+p7qEPj46EAAAAAAAAAD/////////////////////AAAAAAADEREREREQ" +
            "EBARERAFAhUUFRQAAAljfHd2fr/Ohkg9PRQAAAAAAAAA/////////////////////wAAAAAAABEREREREBARERERABESExUAAAAcXn12d3en05ZfPTcRAAAAAAAA" +
            "AP///////////////////wAAAAAAAAMREREREREREREQCgAODAANCwAAGkyFeXZ3eaaBVTwwDwAAAAAAAAD//////////////////wAAAAAAAAAAERERERERERER" +
            "CAAAAAAREREIABI4bXV2d3mWdVg9MA0AAAAAAAAAAP///////////wAAAAAAAAAAAAAAAA4RERAREQAAAAAABwwPERAPBAANIERTcnZ2ho1nPSUIAAAAAAAAAAD/" +
            "/////////wAAAAAAAAAAAAAAAAAAAAAAAAAACw4PEBIRERINBwAADRYpR1t2e4GKaTwXAAAAAQEBAAAA/////////wAAAAAAAAAAAAAAAAAAAAAODg4QEREQEhIS" +
            "EhMSCQEAABAXJTVCWXJuUEM5EgAABQYIAQAAAP////8AAAAAAAAAAAUEAwMDAAAAAAAJEREREREREBEPEBAOCAcBAAASFzExMz08Pzo6LAAAAAAGBQAAAAD//wAA" +
            "AAAAAAAAAAUFBQMDAwMAAAAADxERERERERAODQsMCwgHAQAADRooMTEwLS82LRkAAAAAAAAAAAAA/wAAAAAAAAAAAAUFBQUDAwMDAAAAABAREREREREPDQwLCgoI" +
            "CAEAAAAFEScpKCokHBMAAAAAAAAAAAAA/wAAAAAAAAACAAAABQQFBAMDAwAABBQTEhEREREREA8MCgkJCQkBAAAAChAYHxQTDw0JAAAAAAAAAAAAAP8AAAAAAAID" +
            "BAUEAAQEBAQDAwMAChUVFxMSExISEhAQDQoJCAkKAQEAAAAACw0ECAoAAAAAAAAAAAAA////AAAAAAMDBAQEBQIABAQEAwMDAB4aFhUTEhEREhIQDw4NCggJCgEB" +
            "AAAAAAAAAAAAAAAAAAAAAAAA/////wAAAAIDAwQEBAUEAAAABAMAABAWEhMVEBEREBITEhAODgsLAwEBAAAAAAAAAAAAAAAAAAAAAAAAAP////8AAAACAwMDBAQF" +
            "BQMAAAAAAAAXFxEREhISERERExMRDwsIAQEBAAAAAAAAAAECAgICAgEAAAAAAAAA////AAAAAgMDBAQEBQYEAwAAAAAAGBcRERERERARCgcKCAkDAQEBAAAAAAAB" +
            "AgMDBAQEBAQEAgEAAAAAAAD//wAAAAIEBAQEBQYGBw4DAAAAAAAXFhUWFBQREQkEBQYEAQEAAAAAAAECAwQEBAQEGhsbFwcIAQAAAAAA//8AAAAGCQ8EBgcNDhAS" +
            "FBYAAAAAChkaJBYUEgcBAQEBAQEAAAAAAAIEBBgnEQ8REhgaGxsbDQ8BAQAAAAD/AAAABwUZHAwLDA4RERUZGgAAABsZKB8WFAMAAAABAQEAAAAAAAEEICAhKCkl" +
            "FRwmJSQbGxoUFQEAAAAA/wAAAAwSGxshIxkRERElHBwaAAARDBsbBgAAAAAAAAAAAAAAAAEEFx0aFRQUFxkiIR8iGxoZFxcDAAAAAP8AAAAIExghIyMlJSUlJiYf" +
            "HQAAAAAAAAAAAAAAAAAAAAAAAAEEGiEaFRQUFBUXHBYWEBIZGRgYCwEAAAD/AAAAAAwYIiMkJSUmJyYmIR8AAAAAAAAAAAAAAAAAAAAAAAABBCceFBQUFBQVFRMQ" +
            "Dw4OGBobGhEBAAAA/wAAAAAIFyEkJScnKCgnJCYsJiYmJgAAAAAAAAAAAAAAAQEBAgQqCxMVFBQUEhANDAwLDBwbGhkWAQAAAP//AAAAAA8WJCgpKSkoJyYxMTEz" +
            "OCwAAAAAAAAAAAAAAQEBAQIEGgYIFxUVDgsLCwsNDg8cGhkXFQEAAAD//wAAAAAIEiApKSkpKCgqLzAxKyYkAAAAAAAAAAAAAAEBAQEBBCYIBgIKDAoEDQ0NEhwd" +
            "HRYXFBEBAAAA//8AAAAACA8TKSkpKSgoKSYmJgAAAAAAAAAAAAAAAAABAQEBAQEjCggBAQUEAgsKDRodHxcWFg4CAAAAAP///wAAAAANERspKSggEw8AAAAAAAAA" +
            "AAD//wAAAAAAAQEBAQEBCRsIBQEECQkKCAoKFRYWFggGAQAAAAD///8AAAAAAA8RFxsPCgAAAAAAAAAAAAD/////AAAAAAEBAQEBAQEOEwgFBQ0IBwcHBw0TEwEB" +
            "AQAAAAAA/////wAAAAAAAAAAAAAAAAAAAAAAAP////////8AAAAAAQEBAQEBAQcMCAUHBgICAwQHAgEBAQAAAAAA//////8AAAAAAAAAAAAAAAAAAP//////////" +
            "////AAAAAAAAAQEBAQEBAQECBwMCAgEBAQEBAQAAAAAA//////////8AAAAAAAAAAAAA//////////////////8AAAAAAAAAAAAAAAAAAAABAQEBAQEAAAAAAAAA" +
            "AP///////////////////////////////////////////wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAP//////////////////////////////////////////" +
            "/////wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/////////////////////////////////////////////////////wAAAAD//wAAAAAAAAAAAAAAAAD/////////" +
            "/w==";

        private static readonly byte[] Map = Convert.FromBase64String(Packed);
        private static readonly float[] ToOutside = Distances(b => b == Outer), ToLand = Distances(b => b > 0 && b < Outer);

        /// <summary>The points outside that lie next to one that isn't: where a tornado can leave.</summary>
        internal static readonly Point2[] Exits = Edges();

        /// <summary>Works the map out now, not at the first tornado.</summary>
        internal static void Warm() => Outside(new Point2(0, 0));

        private static int Index(double v) => (int)Math.Round((v - Least) / Spacing);

        private static byte At(double x, double z)
        {
            int i = Index(x), j = Index(z);
            return i < 0 || j < 0 || i >= Side || j >= Side ? Outer : Map[i * Side + j];
        }

        /// <summary>Out over the sea, past the island's edge.</summary>
        internal static bool Outside(Point2 p) => At(p.X, p.Z) == Outer;

        internal static bool Land(Point2 p)
        {
            byte b = At(p.X, p.Z);
            return b > 0 && b < Outer;
        }

        /// <summary>The land's height there within some metres, or the sea's.</summary>
        internal static double Height(double x, double z)
        {
            double i = Math.Floor((x - Least) / Spacing), j = Math.Floor((z - Least) / Spacing);
            double u = (x - Least) / Spacing - i, v = (z - Least) / Spacing - j, x0 = Least + i * Spacing, z0 = Least + j * Spacing;
            return PathBuilder.SeaLevel + LifeCurve.Lerp(LifeCurve.Lerp(Over(x0, z0), Over(x0, z0 + Spacing), v),
                                                         LifeCurve.Lerp(Over(x0 + Spacing, z0), Over(x0 + Spacing, z0 + Spacing), v), u);
        }

        private static double Over(double x, double z)
        {
            byte b = At(x, z);
            return b > 0 && b < Outer ? 2 * (b - 1) : 0;
        }

        // How fast the reach of high ground falls off with distance: hills up to 80 m over the sea far, mountains steeply and
        // only 40 m more, so that one doesn't lift the cloud of every tornado on the island.
        private const double Hill = 80, HillSlope = 0.12, PeakSlope = 0.4, PeakMore = 40;
        private static readonly float[] Rounds = AroundAll();

        /// <summary>How high the land round there reaches, the less the farther off it is: a tornado's cloud stays up over
        /// that. It changes by 0.4 m a metre at most, and by 0.12 at the coast.</summary>
        internal static double Around(double x, double z)
        {
            double i = Math.Max(0, Math.Min(Side - 1.001, (x - Least) / Spacing)), j = Math.Max(0, Math.Min(Side - 1.001, (z - Least) / Spacing));
            int a = (int)i, b = (int)j;
            double u = i - a, v = j - b;
            return PathBuilder.SeaLevel + LifeCurve.Lerp(LifeCurve.Lerp(Rounds[a * Side + b], Rounds[a * Side + b + 1], v),
                                                         LifeCurve.Lerp(Rounds[(a + 1) * Side + b], Rounds[(a + 1) * Side + b + 1], v), u);
        }

        private static float[] AroundAll()
        {
            var hills = new float[Side * Side];
            var peaks = new float[Side * Side];
            for (int n = 0; n < hills.Length; n++)
            {
                peaks[n] = (float)Over(Least + n / Side * Spacing, Least + n % Side * Spacing);
                hills[n] = Math.Min((float)Hill, peaks[n]);
            }
            Spread(hills, HillSlope);
            Spread(peaks, PeakSlope);
            for (int n = 0; n < hills.Length; n++) hills[n] = Math.Max(hills[n], Math.Min(peaks[n], hills[n] + (float)PeakMore));
            return hills;
        }

        // Two sweeps, as for the distances: each point is at least as high as a neighbour less the fall between them.
        private static void Spread(float[] all, double slope)
        {
            float straight = (float)(slope * Spacing), across = straight * 1.4142f;
            for (int sweep = 0; sweep < 2; sweep++)
            {
                int way = sweep == 0 ? 1 : -1;
                for (int n = 0; n < all.Length; n++)
                {
                    int at = way > 0 ? n : all.Length - 1 - n, i = at / Side, j = at % Side;
                    Raise(all, at, i - way, j, straight);
                    Raise(all, at, i, j - way, straight);
                    Raise(all, at, i - way, j - way, across);
                    Raise(all, at, i - way, j + way, across);
                }
            }
        }

        private static void Raise(float[] all, int at, int i, int j, float fall)
        {
            if (i >= 0 && j >= 0 && i < Side && j < Side) all[at] = Math.Max(all[at], all[i * Side + j] - fall);
        }

        /// <summary>Metres to the nearest place outside; 0 there.</summary>
        internal static double OutsideIn(Point2 p) => Look(ToOutside, p);

        /// <summary>Metres to the nearest land, for places on the map.</summary>
        internal static double LandIn(Point2 p) => Look(ToLand, p);

        private static double Look(float[] all, Point2 p)
        {
            int i = Math.Max(0, Math.Min(Side - 1, Index(p.X))), j = Math.Max(0, Math.Min(Side - 1, Index(p.Z)));
            return all[i * Side + j];
        }

        // Two sweeps over the map, each point from its neighbours: right within a few percent.
        private static float[] Distances(Func<byte, bool> target)
        {
            var d = new float[Side * Side];
            for (int i = 0; i < d.Length; i++) d[i] = target(Map[i]) ? 0 : 1e6f;
            const float straight = (float)Spacing, across = (float)(Spacing * 1.4142);
            for (int sweep = 0; sweep < 2; sweep++)
            {
                int way = sweep == 0 ? 1 : -1;
                for (int n = 0; n < d.Length; n++)
                {
                    int at = way > 0 ? n : d.Length - 1 - n, i = at / Side, j = at % Side;
                    Near(d, at, i - way, j, straight);
                    Near(d, at, i, j - way, straight);
                    Near(d, at, i - way, j - way, across);
                    Near(d, at, i - way, j + way, across);
                }
            }
            return d;
        }

        private static void Near(float[] d, int at, int i, int j, float step)
        {
            if (i >= 0 && j >= 0 && i < Side && j < Side) d[at] = Math.Min(d[at], d[i * Side + j] + step);
        }

        private static Point2[] Edges()
        {
            var edges = new List<Point2>();
            for (int i = 0; i < Side; i++)
                for (int j = 0; j < Side; j++)
                {
                    float d = ToOutside[i * Side + j];
                    // The map's own rim leads out as well.
                    bool rim = i == 0 || j == 0 || i == Side - 1 || j == Side - 1;
                    if (d > 0 ? rim : Beside(i, j)) edges.Add(new Point2(Least + i * Spacing, Least + j * Spacing));
                }
            return edges.ToArray();
        }

        private static bool Beside(int i, int j)
        {
            for (int a = Math.Max(0, i - 1); a <= Math.Min(Side - 1, i + 1); a++)
                for (int b = Math.Max(0, j - 1); b <= Math.Min(Side - 1, j + 1); b++)
                    if (ToOutside[a * Side + b] > 0) return true;
            return false;
        }
    }
}
