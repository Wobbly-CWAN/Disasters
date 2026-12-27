using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>Every entry in the mods menu has an icon that loads (B240), read from the menu's source and the embedded PNGs.</summary>
internal static class IconTests
{
    internal static void Run(Action<string, bool, string> check)
    {
        string menu = Text("source/DisasterMenu.cs") + Text("source/SummonPages.cs"), icons = Text("source/Icons.cs");

        // Each call that makes an entry: the root, page.AddButton and the like, and our own SummonButton.
        var bare = new List<string>();
        var used = new HashSet<string>();
        int entries = 0;
        foreach (Match m in Regex.Matches(menu, @"(?<!void )\b(ModMenu\.Add\w*|page\.Add\w+|SummonButton)\(([^\r\n]*)"))
        {
            entries++;
            var icon = Regex.Match(m.Groups[2].Value, @"\bIcons\.(\w+)");
            if (icon.Success) used.Add(icon.Groups[1].Value);
            else if (!Regex.IsMatch(m.Groups[2].Value, @"^label, icon,")) bare.Add(m.Value.Trim());
        }
        check("B240 every menu entry is given an icon", entries >= 5 && bare.Count == 0, $"{entries} calls; without: {string.Join(" | ", bare)}");

        var files = Regex.Matches(icons, @"ModIcon (\w+) = Own\(""([^""]+)""\)").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        check("B240 each has its own picture", used.Count >= 4 && used.All(files.ContainsKey) && files.Values.Distinct().Count() == files.Count,
              string.Join(", ", files.Select(f => f.Key + "=" + f.Value)));
        check("B240 the mod embeds them", Text("source/Disasters.csproj").Contains(@"<EmbeddedResource Include=""Icons/*.png"" LogicalName=""%(Filename)%(Extension)"" />"), "");
        foreach (var file in files.Values)
        {
            var png = Bytes("icon/" + file);
            string fault = png == null ? "no such file" : Fault(png);
            check("B240 " + file + " is a small square PNG with a clear edge", fault == null, fault ?? png.Length + " bytes");
        }
    }

    // Decodes an 8-bit RGBA PNG as far as its pixels' length and corners: what is wrong with it, or null.
    private static string Fault(byte[] png)
    {
        if (png.Length > 20000) return png.Length + " bytes";
        if (!png.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "not a PNG";
        int width = 0, height = 0;
        var data = new MemoryStream();
        for (int at = 8; at + 12 <= png.Length;)
        {
            int length = Int(png, at);
            string kind = Encoding.ASCII.GetString(png, at + 4, 4);
            if (kind == "IHDR")
            {
                width = Int(png, at + 8); height = Int(png, at + 12);
                if (png[at + 16] != 8 || png[at + 17] != 6 || png[at + 20] != 0) return "not plain 8-bit RGBA";
            }
            if (kind == "IDAT") data.Write(png, at + 8, length);
            at += 12 + length;
        }
        if (width != height || width < 64 || width > 128) return $"{width}x{height}";
        data.Position = 0;
        var raw = new MemoryStream();
        using (var z = new ZLibStream(data, CompressionMode.Decompress)) z.CopyTo(raw);
        if (raw.Length != height * (width * 4 + 1)) return "its pixels are cut short";
        // The first row's first pixel is the same under every PNG filter.
        return raw.ToArray()[4] == 0 ? null : "its corner isn't clear";
    }

    private static int Int(byte[] b, int at) => b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3];

    private static byte[] Bytes(string name)
    {
        using (var s = typeof(IconTests).Assembly.GetManifestResourceStream(name))
        {
            if (s == null) return null;
            var copy = new MemoryStream();
            s.CopyTo(copy);
            return copy.ToArray();
        }
    }

    private static string Text(string name) => Encoding.UTF8.GetString(Bytes(name));
}
