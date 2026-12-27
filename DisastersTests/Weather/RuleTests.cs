using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DisastersTests.Weather;

/// <summary>The one-way rule that keeps the weather easy to take out, read from the sources: the weather uses nothing from the
/// mod outside its folder, and the mod reaches it only through ModSea and, to run it, WeatherModule.</summary>
internal static class RuleTests
{
    private const string Inside = "rule/inside/", Outside = "rule/outside/";

    internal static void Run(Action<string, bool, string> check)
    {
        var inside = Sources(Inside);
        var outside = Sources(Outside);
        foreach (var source in Sources("source/").Where(s => s.Key.EndsWith(".cs", StringComparison.Ordinal))) outside.Add(source.Key, source.Value);
        check("weather rule: the sources are there to read", inside.ContainsKey("WeatherModule.cs") && outside.ContainsKey("Plugin.cs"),
              $"{inside.Count} weather files, {outside.Count} others");

        var theirs = Declared(outside.Values);
        theirs.ExceptWith(Declared(inside.Values));
        var broken = inside.SelectMany(f => Uses(f.Value, theirs.Except(Members(f.Value)).ToHashSet()).Select(u => f.Key + ": " + u)).ToList();
        check("weather rule: the weather uses nothing from the rest of the mod", broken.Count == 0,
              broken.Count == 0 ? $"{theirs.Count} names looked for" : string.Join(", ", broken));

        // A rule that finds nothing must be able to find something.
        var planted = Uses(Code("using Disasters; // Storm\n var a = $\"{Storm.Find()}\"; Plugin.Write.LogInfo(\"Engine\"); Disasters.Engine.End(); x.Island = 1;"),
                           new HashSet<string> { "Storm", "Plugin", "Engine", "Island" }).ToList();
        check("weather rule: a use of the rest of the mod is found", planted.SequenceEqual(new[] { "using Disasters", "Disasters.Engine", "Storm", "Plugin" }),
              string.Join(", ", planted));

        var reached = new List<string>();
        foreach (var file in outside)
            foreach (Match m in Regex.Matches(file.Value, @"(?<![\w.])(?:Disasters\.)?Weather\.(\w+)|\busing\s+Disasters\.Weather\b"))
            {
                var name = m.Groups[1].Value;
                if (name != "ModSea" && !(name == "WeatherModule" && file.Key == "Plugin.cs")) reached.Add(file.Key + ": " + m.Value);
            }
        check("weather rule: the mod reaches the weather only through ModSea", reached.Count == 0,
              reached.Count == 0 ? "and WeatherModule from Plugin" : string.Join(", ", reached));

        var events = inside.SelectMany(f => Regex.Matches(f.Value, @"Flood|Tsunami|Tornado").Select(m => f.Key + ": " + m.Value)).Distinct().ToList();
        check("B927 weather rule: the weather names no disaster", events.Count == 0,
              events.Count == 0 ? $"{inside.Count} files" : string.Join(", ", events));

        var water = outside.Where(f => f.Key.StartsWith("Water/", StringComparison.Ordinal)).ToList();
        var named = water.SelectMany(f => Regex.Matches(f.Value, @"Flood|Tsunami|Tornado").Select(m => f.Key + ": " + m.Value)).Distinct().ToList();
        check("water rule: what flood and tsunami share knows neither", water.Count > 0 && named.Count == 0,
              named.Count == 0 ? $"{water.Count} files" : string.Join(", ", named));
    }

    private static Dictionary<string, string> Sources(string prefix)
    {
        var assembly = typeof(RuleTests).Assembly;
        return assembly.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(n => n.Substring(prefix.Length), n =>
            {
                using var reader = new StreamReader(assembly.GetManifestResourceStream(n));
                return Code(reader.ReadToEnd());
            });
    }

    // Without comments and the text of strings; what an interpolated string computes stays.
    private static string Code(string source) => Regex.Replace(source,
        @"//[^\n]*|/\*.*?\*/|(\$@|@\$|\$)""(?:[^""\\]|\\.)*""|@""(?:[^""]|"""")*""|""(?:[^""\\\n]|\\.)*""|'(?:[^'\\]|\\.)+'",
        m => m.Groups[1].Success ? " " + string.Join(" ", Regex.Matches(m.Value, @"(?<!\{)\{([^{}]+)\}").Select(x => x.Groups[1].Value)) + " " : " ",
        RegexOptions.None);

    // The namespace's own types: a nested one can't be used without the name of the type it is in.
    private static HashSet<string> Declared(IEnumerable<string> sources) => sources
        .SelectMany(s => Regex.Matches(s, @"\b(?:class|struct|enum|interface|record)\s+([A-Z]\w*)|\bdelegate\s+[\w<>\[\]]+\s+([A-Z]\w*)")
            .Where(m => s.Take(m.Index).Count(c => c == '{') - s.Take(m.Index).Count(c => c == '}') <= 1))
        .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToHashSet();

    // A field, property or method of the weather's own hides a type of the same name from its file's code.
    private static IEnumerable<string> Members(string code) =>
        Regex.Matches(code, @"\b(?:internal|private|public)\b[^;{}()=\n]*[({;=]")
            .Where(m => !Regex.IsMatch(m.Value, @"\b(?:class|struct|enum)\b"))
            // Several fields may be declared at once.
            .SelectMany(m => Regex.Matches(m.Value, @"\s([A-Z]\w*)\s*(?=[({;,=])")).Select(m => m.Groups[1].Value);

    // A name after a dot is a member of something else, so only the full name of the mod counts there.
    private static IEnumerable<string> Uses(string code, HashSet<string> theirs) =>
        Regex.Matches(code, @"\busing\s+Disasters(?=\s*;)").Select(m => "using Disasters")
            .Concat(Regex.Matches(code, @"(?<!namespace\s)(?<!using\s)\bDisasters\.(?!Weather\b)\w+").Select(m => m.Value))
            .Concat(Regex.Matches(code, @"(?<![\w.])[A-Z]\w*").Select(m => m.Value).Where(theirs.Contains))
            .Distinct();
}
