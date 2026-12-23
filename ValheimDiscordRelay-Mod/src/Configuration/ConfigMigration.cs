// ConfigMigration.cs - Reads values from the settings of older versions (split out of ModSettings, release ...

using System.Collections;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Configuration;

/// <summary>Reads values from the settings of older versions (split out of ModSettings, release gate G04).</summary>
internal static class ConfigMigration
{
    private const int PairSize = 2;

    /// The value the player had in an entry that moved (still in the file as an orphan before DropRemoved deletes it):
    /// the first of the given (section, key, section, key, ...) pairs that holds a bool; true when there is none.
    internal static bool Old(ConfigFile c, params string[] sectionAndKey)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigMigration.Old(c={c})");
        }

        // OrphanedEntries is not a public member of every BepInEx 5 build (ConfigTools.DropRemoved reaches it the same
        // way)
        PropertyInfo orphans = AccessTools.Property(typeof(ConfigFile), "OrphanedEntries");
        IDictionary dict = orphans != null ? orphans.GetValue(c, null) as IDictionary : null;
        for (int i = 0; dict != null && i + 1 < sectionAndKey.Length; i += PairSize)
        {
            var def = new ConfigDefinition(sectionAndKey[i], sectionAndKey[i + 1]);
            bool b;
            if (dict.Contains(def) && bool.TryParse((dict[def] as string ?? "").Trim(), out b))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"ConfigMigration.Old: returns {b}");
                }

                return b;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigMigration.Old: returns true - inputs (c={c})");
        }

        return true;
    }

    /// <summary>
    ///     Until 2.1.2 the report window had the same gamepad combo as the KY hub, so one press opened both. A player
    ///     who still has both on that combo gets the new default for the window; every other choice stays.
    /// </summary>
    internal static void LeaveHubPad(ConfigFile c, string section, string key, string newCombo)
    {
        bool found = Chainloader.PluginInfos.TryGetValue("com.kydldev.KydlCore", out PluginInfo core);
        ConfigEntry<string> hub = null;
        bool known = found && core.Instance != null &&
                     core.Instance.Config.TryGetEntry("General", "Hub Gamepad Combo", out hub);
        bool same = c.TryGetEntry(section, key, out ConfigEntry<string> mine) && known && mine.Value == hub.Value;
        if (same)
        {
            mine.Value = newCombo;
        }

        ModLog.Verbose($"ConfigMigration.LeaveHubPad: hub combo {hub?.Value}, {key} was the same={same}, now " +
                       $"{mine?.Value}");
    }
}
