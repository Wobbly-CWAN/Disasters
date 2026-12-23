// Keeping the storm out of buildings, without the game: B250 rooms found in a made-up house, B251 a puff stops at a room's
// edge, B252 a lifted part ends over the ceiling, B253 the lift is there in time, B254 the tiles held and read, B255 rays.
using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

internal static class RoomTests
{
    private struct Box
    {
        internal double X0, X1, Y0, Y1, Z0, Z1;
        internal bool Roof;
    }

    // Boxes, as colliders: a ray sees a box's face only from outside it.
    private sealed class World
    {
        internal readonly List<Box> Boxes = new List<Box>();

        internal void Add(double x0, double x1, double y0, double y1, double z0, double z1, bool roof = true) =>
            Boxes.Add(new Box { X0 = x0, X1 = x1, Y0 = y0, Y1 = y1, Z0 = z0, Z1 = z1, Roof = roof });

        internal bool Down(double x, double y, double z, double least, out double height, out bool roof)
        {
            height = double.MinValue;
            roof = false;
            foreach (var b in Boxes)
                if (x >= b.X0 && x <= b.X1 && z >= b.Z0 && z <= b.Z1 && b.Y1 <= y && b.Y1 >= least && b.Y1 > height)
                {
                    height = b.Y1;
                    roof = b.Roof;
                }
            return height > double.MinValue;
        }

        internal double Up(double x, double y, double z, double most)
        {
            foreach (var b in Boxes)
                if (x >= b.X0 && x <= b.X1 && z >= b.Z0 && z <= b.Z1 && b.Y0 >= y && b.Y0 < most) most = b.Y0;
            return most;
        }

        internal RoomField Field() => new RoomField(Down, Up);

        // Floor at 0, ceiling at 3, roof's top at 4, 8 x 8 m from (x, z), with a door in the south wall.
        internal void House(double x, double z, double wide = 8)
        {
            Add(x, x + wide, -0.2, 0, z, z + wide);
            Add(x, x + wide, 3, 4, z, z + wide);
            Add(x, x + 0.3, 0, 3, z, z + wide);
            Add(x + wide - 0.3, x + wide, 0, 3, z, z + wide);
            Add(x, x + wide, 0, 3, z + wide - 0.3, z + wide);
            Add(x, x + 3, 0, 3, z, z + 0.3);
            Add(x + 5, x + wide, 0, 3, z, z + 0.3);
        }

        internal static World Open()
        {
            var w = new World();
            w.Add(-2000, 2000, -30, -5, -2000, 2000, false);   // terrain under everything
            return w;
        }
    }

    private static RoomEye Eye(double x, double y, double z, bool inside = false) => new RoomEye { X = x, Y = y, Z = z, Inside = inside, Near = true };

    private static void ReadAll(RoomField field, IList<RoomEye> eyes, double now = 0)
    {
        for (int i = 0; i < RoomField.MostTiles && field.Read(eyes, now); i++) { }
    }

    internal static void Run(Action<string, bool, string> check)
    {
        Spans(check);
        Shrink(check);
        Lengths(check);
        InTime(check);
        Budget(check);
        Rays(check);
    }

    private static void Spans(Action<string, bool, string> check)
    {
        var world = World.Open();
        world.House(0, 0);
        world.Add(2, 3, 0, 1, 2, 3);                      // a table
        world.Add(0, 8, -3.2, -3, 0, 8);                  // a cellar under it
        world.Add(20, 28, 3, 4, 0, 8, false);             // a road bridge
        world.Add(20, 28, -0.2, 0, 0, 8, false);
        world.Add(40, 48, 3, 4, 0, 8, false);             // a hill's overhang
        world.Add(40, 48, -0.2, 0, 0, 8, false);
        var field = world.Field();
        ReadAll(field, new[] { Eye(24, 1.6, 4) });
        ReadAll(field, new[] { Eye(12, 1.6, 4) });
        check("B250 a house is a room from floor to ceiling",
              field.Within(5.5, 0.1, 5.5) && field.Within(5.5, 2.9, 5.5) && !field.Within(5.5, 3.5, 5.5) && !field.Within(9.5, 1, 5.5),
              $"share in the middle {field.Share(4.5, 1.6, 4.5):F2}, at the door {field.Share(4, 1.6, 0.5):F2}");
        check("B250 a table and a cellar don't break it", field.Within(2.5, 2, 2.5) && field.Within(5.5, 1, 5.5), "over the table and beside it");
        ReadAll(field, new[] { Eye(32, 1.6, 4) });
        check("B250 a road and the terrain are no roof", !field.Within(24.5, 1.5, 4.5) && !field.Within(44.5, 1.5, 4.5), "under both");
        ReadAll(field, new[] { Eye(4, 1.6, 4) });
        double inside = field.Share(4.5, 1.6, 4.5), door = field.Share(4, 1.6, 0.5), out_ = field.Share(4, 1.6, -4);
        check("B250 the camera's share goes by where it is", inside == 1 && door > 0.2 && door < 0.8 && out_ == 0,
              $"{inside:F2} inside, {door:F2} at the door, {out_:F2} outside");
    }

    private static void Shrink(Action<string, bool, string> check)
    {
        var world = World.Open();
        world.House(0, 0);
        var field = world.Field();
        ReadAll(field, new[] { Eye(4, 1.6, -4) });
        var rng = new Random(5);
        double Random(double from, double to) => from + rng.NextDouble() * (to - from);
        double deepest = 0, jump = 0, cut = 0;
        for (int n = 0; n < 2000; n++)
        {
            double x = Random(-12, 20), y = Random(-1, 12), z = Random(-12, 20), r = Random(0.3, 8);
            double left = r * RoomField.Fit(field.Distance(x, y, z, r), r, 0.3);
            // How far into the room it reaches: its radius less the distance to the nearest of the room's cells.
            deepest = Math.Max(deepest, left - field.Distance(x, y, z, 20));
            double dx = Random(-1, 1), dy = Random(-1, 1), dz = Random(-1, 1), l = 0.05 / Math.Max(1e-6, Math.Sqrt(dx * dx + dy * dy + dz * dz));
            double moved = r * RoomField.Fit(field.Distance(x + dx * l, y + dy * l, z + dz * l, r), r, 0.3);
            if (left > 0 && moved > 0) jump = Math.Max(jump, Math.Abs(moved - left));
            else cut = Math.Max(cut, Math.Abs(moved - left) - 0.12 * r);
        }
        check("B251 no puff reaches more than 0.3 m into a room", deepest <= 0.3 + 1e-6, $"{deepest:F2} m");
        check("B251 it shrinks without a jump, down to the speck that is left out", jump <= 0.1 && cut <= 0.1, $"{jump:F3} m, {cut:F3} m over the cut");
        check("B251 nothing in a room", RoomField.Fit(field.Distance(4.5, 1.5, 4.5, 3), 3, 1.5) == 0
              && RoomField.Fit(field.Distance(4.5, 30, 4.5, 3), 3, 1.5) == 1, "in it and far over it");
    }

    private static void Lengths(Action<string, bool, string> check)
    {
        bool all = true;
        var worst = "";
        foreach (double h in new[] { 50.0, 78, 120, 440 })
            for (double ceiling = 4; ceiling <= 25; ceiling++)
                for (int part = 0; part < PartReach.Parts; part++)
                {
                    double unit = h / PartReach.Units, length = PartReach.Length(part, 1, ceiling, unit);
                    double bottom = (LifeState.MeshTop - length * (LifeState.MeshTop - PartReach.Bottom(part))) * unit;
                    if (bottom >= ceiling + PartReach.Clear - 1e-6 || length == PartReach.Least) continue;
                    all = false;
                    worst = $"part {part} of {h} m under {ceiling} m: ends at {bottom:F1}";
                }
        check("B252 a lifted part ends over the ceiling, or is at half its length", all, worst);
        check("B252 a short one stays short", PartReach.Length(PartReach.Funnel, 0.4, 6, 1) == 0.4, "");
    }

    private static void InTime(Action<string, bool, string> check)
    {
        var world = World.Open();
        world.House(0, 0);
        var field = world.Field();
        var eyes = new[] { Eye(4, 1.6, -10) };
        ReadAll(field, eyes);
        var cells = new List<RoomCell>();
        field.Cells(eyes, cells);
        const double height = 78, step = 1.0 / 60;
        double unit = height / PartReach.Units, late = 0;
        int reached = 0;
        var raised = new Raise[PartReach.Parts];
        for (double x = 250; x > -250; x -= 8 * step)
            for (int part = 0; part < PartReach.Parts; part++)
            {
                raised[part].Step(PartReach.Crossed(part, cells, x, 0, 4, unit, 1), step);
                foreach (var c in cells)
                {
                    double d = Math.Sqrt((c.X - x) * (c.X - x) + (c.Z - 4) * (c.Z - 4));
                    if (!PartReach.Crosses(part, d, c.Floor / unit, c.Ceiling / unit, unit, 1, 0)) continue;
                    reached++;
                    late = Math.Max(late, c.Ceiling - raised[part].Height);
                }
            }
        check("B253 a tornado passing a house is lifted over it before any part reaches it", reached > 0 && late <= 1e-6,
              $"{cells.Count} cells, short by {late:F1} m at most");
        check("B253 it comes down again after", raised.All(r => r.Height == 0), string.Join(" ", raised.Select(r => r.Height.ToString("F1"))));
    }

    private static void Budget(Action<string, bool, string> check)
    {
        var world = World.Open();
        world.House(0, 0);
        var field = world.Field();
        int most = 0, fastest = 0;
        var rng = new Random(9);
        var eyes = Enumerable.Range(0, 4).Select(i => Eye(400 * i, 1.6, 0, true)).ToArray();
        for (int frame = 0; frame < 3000; frame++)
        {
            // Walking, jumping floors and now and then a teleport.
            for (int i = 0; i < eyes.Length; i++)
            {
                eyes[i].X += 0.1;
                eyes[i].Y = 1.6 + 4 * ((frame / 300 + i) % 3);
                if (rng.Next(900) == 0) eyes[i].Z += 500;
            }
            int before = field.TilesRead;
            field.Read(eyes, frame / 60.0);
            most = Math.Max(most, field.Held);
            fastest = Math.Max(fastest, field.TilesRead - before);
        }
        check("B254 four cameras never hold more than 500 tiles, and one tile is read a frame", most <= RoomField.MostTiles && fastest == 1,
              $"{most} tiles at most, {fastest} a frame");
    }

    // A village of houses 14 m apart: what one camera casts while it fills, and every second after.
    private static void Rays(Action<string, bool, string> check)
    {
        var world = World.Open();
        world.Add(-200, 200, -0.2, 0, -200, 200, false);
        for (int i = -4; i <= 4; i++)
            for (int k = -4; k <= 4; k++)
                world.House(i * 14, k * 14);
        foreach (bool inside in new[] { false, true })
        {
            var field = world.Field();
            var eyes = new[] { Eye(4, 1.6, inside ? 4 : -4, inside) };
            int frames = 0, tileMost = 0;
            while (true)
            {
                long before = field.Rays;
                if (!field.Read(eyes, frames / 60.0)) break;
                tileMost = Math.Max(tileMost, (int)(field.Rays - before));
                frames++;
            }
            long filled = field.Rays;
            int tiles = field.Held;
            for (int f = frames; f < frames + 3600; f++) field.Read(eyes, f / 60.0);
            double second = (field.Rays - filled) / 60.0;
            int bound = RoomField.Side * RoomField.Side * (2 * RoomField.MostHits - 1);
            check($"B255 rays, a camera {(inside ? "indoors" : "outside")}", tileMost <= bound && second < filled,
                  $"{tiles} tiles, {filled} rays in {frames} frames to fill (most {tileMost} a tile), then {second:F0} a second");
        }
    }
}
