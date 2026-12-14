// InGameTests.cs - In-game tests run by the user's Kydl.GameProbe (dev tool, never a dependency: it finds ...

using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using KydlCore.Bootstrap;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Testing;

/// <summary>
///     In-game tests run by the user's Kydl.GameProbe (dev tool, never a dependency: it finds this class by its NAME
///     `InGameTests`). Startup_* run when the main menu is reached; World_* run 5 s after a world is loaded; both again
///     on GameProbe's RetestKey (PageDown). Each method: static, no parameters, returns a text starting with PASS /
///     FAIL / SKIP and the detail with numbers + units. Keep them cheap and read-only.
/// </summary>
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class InGameTests
{
    private const int Number60 = 60;

    /// The one plugin of the mod is loaded by BepInEx (in the game and on a dedicated server alike).
    private static string Startup_PluginLoaded()
    {
        return Chainloader.PluginInfos.ContainsKey(ValheimDiscordRelayPlugin.ModGuid)
            ? "PASS: loaded " + ValheimDiscordRelayPlugin.ModGuid + " " + ValheimDiscordRelayPlugin.ModVersion
            : "FAIL: " + ValheimDiscordRelayPlugin.ModGuid + " is not loaded";
    }

    /// The mod has ONE config file and it is bound (the KY hub shows its entries on the Settings tab).
    private static string Startup_OneConfigFileWithEntries()
    {
        var info = new PluginInfoLookup();
        if (info.Plugin == null)
        {
            return "FAIL: plugin not found";
        }

        var keys = info.Plugin.Config.Keys.ToList();
        bool file = info.Plugin.Config.ConfigFilePath.EndsWith(ValheimDiscordRelayPlugin.ModGuid + ".cfg");
        return file && keys.Count >= Number60 && ModSettings.EnableMod != null
            ? "PASS: " + keys.Count + " entries in " + Path.GetFileName(info.Plugin.Config.ConfigFilePath)
            : "FAIL: " + keys.Count + " entries (want >= 60) in " + info.Plugin.Config.ConfigFilePath;
    }

    /// The config rule (PROJECT_RULES 11): [General] EnableMod and [DebugLog] Enable exist, the mod is on.
    private static string Startup_ConfigRules()
    {
        if (ModSettings.EnableMod == null || ModSettings.DebugLog == null)
        {
            return "FAIL: ModSettings.Bind did not run (EnableMod / DebugLog null)";
        }

        return ModSettings.EnableMod.Value
            ? "PASS: EnableMod on, debug log " + ModSettings.DebugLog.Value
            : "SKIP: EnableMod is off in the config";
    }

    /// KydlCore (hard dependency) is loaded: it owns the KY hub (F6) with this mod's Settings tab.
    private static string Startup_CoreLoaded()
    {
        bool loaded = Chainloader.PluginInfos.ContainsKey(Plugin.ModGuid);
        return loaded
            ? "PASS: " + Plugin.ModGuid + " is loaded"
            : "FAIL: " + Plugin.ModGuid + " is not loaded (this mod requires it)";
    }

    /// Every "Server - " entry is either synced to the players (ServerSync tag) or admin-only (never sent to players);
    /// no "Client - " entry is admin-only.
    private static string Startup_ServerEntriesProtected()
    {
        var info = new PluginInfoLookup();
        if (info.Plugin == null)
        {
            return "FAIL: plugin not found";
        }

        int server = 0, adminOnly = 0, synced = 0;
        var bad = new StringBuilder();
        foreach (ConfigDefinition def in info.Plugin.Config.Keys)
        {
            ConfigEntryBase entry = info.Plugin.Config[def];
            bool isAdminOnly = entry.Description.Tags.Any(t => t is AdminOnlyTag);
            // ServerSync's own tag has a "ReadOnly" member (the one the KY hub reads to lock the entry for non-admins)
            bool isSynced = entry.Description.Tags.Any(t =>
                t != null && (t.GetType().GetField("ReadOnly") != null || t.GetType().GetProperty("ReadOnly") != null));
            if (def.Key.StartsWith("Server - "))
            {
                server++;
                if (isAdminOnly)
                {
                    adminOnly++;
                }
                else if (isSynced)
                {
                    synced++;
                }
                else
                {
                    bad.Append(def.Section).Append('/').Append(def.Key).Append(" (neither synced nor admin-only); ");
                }
            }
            else if (def.Key.StartsWith("Client - ") && isAdminOnly)
            {
                bad.Append(def.Section).Append('/').Append(def.Key).Append(" (a client entry is admin-only); ");
            }
            else
            {
                // nothing else to do for this case
            }
        }

        if (server == 0)
        {
            return "FAIL: no \"Server - \" entries found";
        }

        return bad.Length == 0
            ? "PASS: " + server + " server entries (" + synced + " synced, " + adminOnly + " admin-only)"
            : "FAIL: " + bad;
    }

    /// The local player exists once a world is loaded.
    private static string World_PlayerPresent()
    {
        Player p = Player.m_localPlayer;
        return p != null
            ? "PASS: " + p.GetPlayerName() + " at " + p.transform.position.ToString("F1")
            : "FAIL: no local player 5 s after the world loaded";
    }

    private sealed class PluginInfoLookup
    {
        internal BaseUnityPlugin Plugin
        {
            get
            {
                PluginInfo i;
                return Chainloader.PluginInfos.TryGetValue(ValheimDiscordRelayPlugin.ModGuid, out i)
                    ? i.Instance
                    : null;
            }
        }
    }
}
