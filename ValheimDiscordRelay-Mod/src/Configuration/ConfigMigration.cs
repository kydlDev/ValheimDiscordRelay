// ConfigMigration.cs - Reads values from the settings of older versions (split out of ModSettings, release ...

using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using KydlCore.Common;

namespace ValheimDiscordRelay.Configuration;

/// <summary>Reads values from the settings of older versions (split out of ModSettings, release gate G04).</summary>
internal static class ConfigMigration
{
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
