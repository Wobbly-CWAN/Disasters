using System;
using System.IO;
using Disasters;

/// <summary>The copy of the save before the first disaster (B341, B342, B913), also in a world that was never saved.</summary>
internal static class BackupTests
{
    internal static void Run(Action<string, bool, string> check)
    {
        const BackupRule.Step make = BackupRule.Step.Make, say = BackupRule.Step.Say, nothing = BackupRule.Step.Nothing;
        var rule = new BackupRule();
        check("B341 a saved world: copied before the first tornado, tried again when that failed, then never again",
              rule.Starting(7, false) == make && !rule.Waits && rule.Starting(7, false) == make && Done(rule, 7) && rule.Starting(7, false) == nothing, "");
        check("B341 loaded again: copied again", rule.Starting(8, false) == make, "");

        rule = new BackupRule();
        check("B341 never saved: said once", rule.Starting(7, true) == say && rule.Waits && rule.Starting(7, true) == nothing, "");
        check("B341 never saved: copied at its first save, asked for once", !rule.FirstSave(7, true) && rule.Waits && rule.FirstSave(7, false) && !rule.Waits, "");
        check("B341 that copy failed: again before the next tornado", rule.Starting(7, false) == make && Done(rule, 7) && rule.Starting(7, false) == nothing, "");
        rule = new BackupRule();
        rule.Starting(7, true);
        check("B341 saved, and a tornado before anyone looked: copied then", rule.Starting(7, false) == make && Done(rule, 7) && !rule.Waits, "");
        rule = new BackupRule();
        rule.Starting(7, true);
        check("B341 the world is left before it was saved: the next one isn't copied for it", !rule.FirstSave(0, false) && !rule.Waits && rule.Starting(9, false) == make, "");

        rule = new BackupRule();
        check("B913 one copy a world, whichever disaster comes first: none before, one at the first, none for the next",
              !rule.Has(7) && !rule.Has(0) && rule.Starting(7, false) == make && Done(rule, 7) && rule.Has(7) && !rule.Has(8)
              && rule.Starting(7, false) == nothing, "");

        var root = Directory.CreateTempSubdirectory("disasters-backup-").FullName;
        try
        {
            var slot = Path.Combine(root, "GameSaves", "SaveSlot_5");
            bool none = BackupRule.NeverSaved(root + "/", 5);
            Directory.CreateDirectory(Path.Combine(slot, "Mods"));
            File.WriteAllText(Path.Combine(slot, "Mods", "cwan.disasters.cfg"), "x");
            bool settings = BackupRule.NeverSaved(root, 5);
            File.WriteAllText(Path.Combine(slot, "SlotInfo.sav"), "x");
            check("B342 no folder, or only the mods' settings in it: never saved; with a save of the game: saved", none && settings && !BackupRule.NeverSaved(root, 5), "");
            check("B342 folder or slot unknown: not taken for never saved, so the backup reports it", !BackupRule.NeverSaved(null, 5) && !BackupRule.NeverSaved("", 5) && !BackupRule.NeverSaved(root, 0), "");
        }
        finally { Directory.Delete(root, true); }
    }

    private static bool Done(BackupRule rule, int world)
    {
        rule.Made(world);
        return true;
    }
}
