using System;
using BepInEx.Configuration;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Report;
using ValheimDiscordRelay.Server;
using ValheimDiscordRelay.Core;
namespace ValheimDiscordRelay;
/// <summary>Reads values from the settings of older versions (split out of ModSettings, release gate G04).</summary>
internal static class ConfigMigration
{
    /// The value the player had in an entry that moved (still in the file as an orphan before DropRemoved deletes it): the first of the
    /// given (section, key, section, key, ...) pairs that holds a bool; true when there is none.
    internal static bool Old(ConfigFile c, params string[] sectionAndKey)
    {
        if (RuleLog.IsOn()) ModLog.Verbose($"ConfigMigration.Old(c={c})");
        // OrphanedEntries is not a public member of every BepInEx 5 build (ConfigTools.DropRemoved reaches it the same way)
        System.Reflection.PropertyInfo orphans = typeof(ConfigFile).GetProperty("OrphanedEntries", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        var dict = orphans != null ? orphans.GetValue(c, null) as System.Collections.IDictionary : null;
        for (int i = 0; dict != null && i + 1 < sectionAndKey.Length; i += 2)
        {
            var def = new ConfigDefinition(sectionAndKey[i], sectionAndKey[i + 1]);
            bool b;
            if (dict.Contains(def) && bool.TryParse((dict[def] as string ?? "").Trim(), out b))
            {
                { var returnedAt86 = b; if (RuleLog.IsOn()) ModLog.Verbose($"ConfigMigration.Old: returns {returnedAt86} (line 86)"); return returnedAt86; }
            }
        }

        { if (RuleLog.IsOn()) ModLog.Verbose($"ConfigMigration.Old: returns true (line 90) - inputs (c={c})"); return true; }
    }
}
