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

        private const string Unreadable = "(unreadable)";

        /// <summary>One save file's values by path. A game save is .NET binary; the slot's picture and the time it was saved
        /// are left out.</summary>
        internal static Dictionary<string, string> Values(string file)
        {
            var values = SaveDump.Read(File.ReadAllBytes(file));
            if (Path.GetFileName(file) != "SlotInfo.sav") return values;
            return values.Where(v => v.Key != "dateTime" && !v.Key.StartsWith("smallImageData", StringComparison.Ordinal))
                         .ToDictionary(v => v.Key, v => v.Value);
        }

        /// <summary>The paths that differ between two folders, as "file:path". A file only one side has is "file:(file)", one
        /// that can't be read is "file:(unreadable)".</summary>
        internal static SortedDictionary<string, string> Folders(string before, string after)
        {
            var changed = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var a = Files(before);
            var b = Files(after);
            if (a.Count == 0 || b.Count == 0) changed["(folder):" + Unreadable] = $"{a.Count} and {b.Count} save files";
            foreach (var name in a.Keys.Union(b.Keys))
            {
                if (!a.ContainsKey(name) || !b.ContainsKey(name))
                {
                    changed[name + ":(file)"] = a.ContainsKey(name) ? "gone" : "new";
                    continue;
                }
                Dictionary<string, string> x, y;
                try
                {
                    x = Values(a[name]);
                    y = Values(b[name]);
                }
                catch (Exception e)
                {
                    changed[name + ":" + Unreadable] = e.GetType().Name + ": " + e.Message;
                    continue;
                }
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

        // The clocks: these change by themselves.
        private static readonly string[] Clocks = { "timeOfDay", "time", "lastplayed", "playtime", "timestep" };

        /// <summary>Every change over the tornado that isn't a clock, or the weather changing as it also did without one
        /// (after a flood its change is ordinary either way).
        /// That the control changed a field too excuses nothing else: it is only said, with both values.</summary>
        internal static List<string> Unexplained(SortedDictionary<string, string> withTornado, SortedDictionary<string, string> control,
                                                 bool flooded = false)
        {
            var bad = new List<string>();
            foreach (var change in withTornado)
            {
                var field = Field(change.Key);
                bool too = control.TryGetValue(change.Key, out var without);
                if (Clocks.Contains(field, StringComparer.OrdinalIgnoreCase) || (field == "weatherIndex" && (too || flooded))) continue;
                bad.Add(change.Key + " " + change.Value + (too ? $" (also in control: {without})" : ""));
            }
            return bad;
        }

        private static string Field(string key)
        {
            var path = key.Substring(key.IndexOf(':') + 1);
            return path.Substring(path.LastIndexOf('.') + 1);
        }
    }
}
