// Compares two copies of a save slot field by field (review M15). Pure, so DisastersTests covers it without the game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DisastersSelfTest
{
    internal static class SaveDiff
    {
        /// <summary>Every value of a JSON text by its path, such as "data.vehicles[2].guid". Text that isn't JSON (a save in
        /// the old binary form) gives one value: its whole content.</summary>
        internal static Dictionary<string, string> Flatten(string text)
        {
            var into = new Dictionary<string, string>();
            int at = 0;
            try
            {
                Space(text, ref at);
                if (at == text.Length || (text[at] != '{' && text[at] != '[')) throw new FormatException();
                Value(text, ref at, "", into);
                Space(text, ref at);
                if (at == text.Length) return into;
            }
            catch (FormatException) { }
            catch (IndexOutOfRangeException) { }
            return new Dictionary<string, string> { { "(whole file)", text } };
        }

        private static void Space(string s, ref int at)
        {
            while (at < s.Length && (char.IsWhiteSpace(s[at]) || s[at] == '\uFEFF')) at++;
        }

        private static void Value(string s, ref int at, string path, Dictionary<string, string> into)
        {
            Space(s, ref at);
            char c = s[at];
            if (c == '{' || c == '[')
            {
                char close = c == '{' ? '}' : ']';
                at++;
                int n = 0;
                Space(s, ref at);
                while (s[at] != close)
                {
                    string child;
                    if (c == '{')
                    {
                        string key = Text(s, ref at);
                        Space(s, ref at);
                        if (s[at++] != ':') throw new FormatException();
                        child = path.Length == 0 ? key : path + "." + key;
                    }
                    else child = path + "[" + n + "]";
                    Value(s, ref at, child, into);
                    n++;
                    Space(s, ref at);
                    if (s[at] == ',') { at++; Space(s, ref at); }
                    else if (s[at] != close) throw new FormatException();
                }
                at++;
                // An emptied list has to show up too.
                into[path + (c == '{' ? "{count}" : "[count]")] = n.ToString();
            }
            else if (c == '"') into[path] = Text(s, ref at);
            else
            {
                int from = at;
                while (at < s.Length && ",}] \r\n\t".IndexOf(s[at]) < 0) at++;
                if (at == from) throw new FormatException();
                into[path] = s.Substring(from, at - from);
            }
        }

        private static string Text(string s, ref int at)
        {
            if (s[at] != '"') throw new FormatException();
            var text = new StringBuilder();
            for (at++; s[at] != '"'; at++)
            {
                if (s[at] == '\\') text.Append(s[at++]);
                text.Append(s[at]);
            }
            at++;
            return text.ToString();
        }

        /// <summary>The paths that differ between two folders, as "file:path". A file only one side has is "file:(file)".</summary>
        internal static SortedDictionary<string, string> Folders(string before, string after)
        {
            var changed = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var a = Files(before);
            var b = Files(after);
            foreach (var name in a.Keys.Union(b.Keys))
            {
                if (!a.ContainsKey(name) || !b.ContainsKey(name))
                {
                    changed[name + ":(file)"] = a.ContainsKey(name) ? "gone" : "new";
                    continue;
                }
                var x = Flatten(File.ReadAllText(a[name]));
                var y = Flatten(File.ReadAllText(b[name]));
                foreach (var path in x.Keys.Union(y.Keys))
                {
                    x.TryGetValue(path, out var was);
                    y.TryGetValue(path, out var now);
                    if (was != now) changed[name + ":" + path] = $"{Short(was)} -> {Short(now)}";
                }
            }
            return changed;
        }

        // The game's own backup copies of a file are not the save.
        private static Dictionary<string, string> Files(string folder) =>
            Directory.GetFiles(folder, "*.sav", SearchOption.TopDirectoryOnly).ToDictionary(f => Path.GetFileName(f), f => f);

        private static string Short(string s) => s == null ? "(none)" : s.Length > 60 ? s.Substring(0, 60) + "..." : s;

        // Time of day, time played and when it was saved.
        private static readonly string[] MayChange = { "time", "date", "lastplayed", "playtime", "timestep" };

        /// <summary>What changed that neither the run without a tornado changed too, nor is a clock.</summary>
        internal static List<string> Unexplained(SortedDictionary<string, string> withTornado, SortedDictionary<string, string> control) =>
            withTornado.Where(c => !control.ContainsKey(c.Key) && !MayChange.Any(m => Field(c.Key).IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0))
                       .Select(c => c.Key + " " + c.Value).ToList();

        private static string Field(string key)
        {
            var path = key.Substring(key.IndexOf(':') + 1);
            return path.Substring(path.LastIndexOf('.') + 1);
        }
    }
}
