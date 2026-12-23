// InGameTests.cs - In-game tests run by the user's Kydl.GameProbe (dev tool, never a dependency: it finds ...

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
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
internal static class InGameTests
{
    private const int FewestSettings = 60;

    /// KydlCore's plugin GUID as text: its Plugin.ModGuid is internal since KydlCore 1.3.0.
    private const string CoreGuid = "com.kydldev.KydlCore";

    /// The one plugin of the mod is loaded by BepInEx (in the game and on a dedicated server alike).
    internal static string Startup_PluginLoaded()
    {
        return Chainloader.PluginInfos.ContainsKey(ValheimDiscordRelayPlugin.ModGuid)
            ? "PASS: loaded " + ValheimDiscordRelayPlugin.ModGuid + " " + ValheimDiscordRelayPlugin.ModVersion
            : "FAIL: " + ValheimDiscordRelayPlugin.ModGuid + " is not loaded";
    }

    /// The mod has ONE config file and it is bound (the KY hub shows its entries on the Settings tab).
    internal static string Startup_OneConfigFileWithEntries()
    {
        var info = new PluginInfoLookup();
        if (info.Plugin == null)
        {
            return "FAIL: plugin not found";
        }

        var keys = info.Plugin.Config.Keys.ToList();
        bool file = info.Plugin.Config.ConfigFilePath.EndsWith(ValheimDiscordRelayPlugin.ModGuid + ".cfg",
            StringComparison.Ordinal);
        return file && keys.Count >= FewestSettings && ModSettings.EnableMod != null
            ? "PASS: " + keys.Count + " entries in " + Path.GetFileName(info.Plugin.Config.ConfigFilePath)
            : "FAIL: " + keys.Count + " entries (want >= 60) in " + info.Plugin.Config.ConfigFilePath;
    }

    /// The config rule (PROJECT_RULES 11): [General] EnableMod and [DebugLog] Enable exist, the mod is on.
    internal static string Startup_ConfigRules()
    {
        if (ModSettings.EnableMod == null || ModSettings.DebugLog == null)
        {
            return "FAIL: ModSettings.Bind did not run (EnableMod / DebugLog null)";
        }

        return ModSettings.EnableMod.Value
            ? "PASS: EnableMod on, debug log " + ModSettings.DebugLog.Value
            : "SKIP: EnableMod is off in the config";
    }

    /// A report window that still has the gamepad combo of the KY hub gets its own; another choice stays (in a config
    /// of its own that is never saved).
    internal static string Startup_WindowPadLeavesTheHubsCombo()
    {
        const string section = "Weekly Report";
        const string hubs = "JoyLTrigger+JoyLBumper+JoyBack";
        const string chosen = "JoyLTrigger+JoyLBumper+JoyButtonB";
        var file = new ConfigFile(Path.Combine(Paths.CachePath, "vdr-window-pad-check.cfg"), false)
        {
            SaveOnConfigSet = false
        };
        ConfigEntry<string> old = file.Bind(section, "Same as the hub", hubs);
        ConfigEntry<string> own = file.Bind(section, "Chosen by the player", chosen);
        ConfigMigration.LeaveHubPad(file, section, old.Definition.Key, ReportConfig.DefaultWindowPad);
        ConfigMigration.LeaveHubPad(file, section, own.Definition.Key, ReportConfig.DefaultWindowPad);
        bool good = old.Value == ReportConfig.DefaultWindowPad && own.Value == chosen;
        return (good ? "PASS: " : "FAIL: ") + $"the hub's combo became {old.Value}, a chosen one is {own.Value}";
    }

    /// KydlCore (hard dependency) is loaded: it owns the KY hub (F6) with this mod's Settings tab.
    internal static string Startup_CoreLoaded()
    {
        bool loaded = Chainloader.PluginInfos.ContainsKey(CoreGuid);
        return loaded
            ? "PASS: " + CoreGuid + " is loaded"
            : "FAIL: " + CoreGuid + " is not loaded (this mod requires it)";
    }

    /// Every "Server - " entry is either synced to the players (ServerSync tag) or admin-only (never sent to players);
    /// no "Client - " entry is admin-only.
    internal static string Startup_ServerEntriesProtected()
    {
        var info = new PluginInfoLookup();
        if (info.Plugin == null)
        {
            return "FAIL: plugin not found";
        }

        ConfigEntryBase[] all = info.Plugin.Config.Keys.Select(def => info.Plugin.Config[def]).ToArray();
        ConfigEntryBase[] server = all.Where(e => IsNamed(e, "Server - ")).ToArray();
        if (server.Length == 0)
        {
            return "FAIL: no \"Server - \" entries found";
        }

        int adminOnly = server.Count(IsAdminOnly);
        int synced = server.Count(e => !IsAdminOnly(e) && IsSynced(e));
        string bad = string.Concat(
            server.Where(e => !IsAdminOnly(e) && !IsSynced(e))
                .Select(e => Named(e) + " (neither synced nor admin-only); ")
                .Concat(all.Where(e => IsNamed(e, "Client - ") && IsAdminOnly(e))
                    .Select(e => Named(e) + " (a client entry is admin-only); ")));
        return bad.Length == 0
            ? "PASS: " + server.Length + " server entries (" + synced + " synced, " + adminOnly + " admin-only)"
            : "FAIL: " + bad;
    }

    private static string Named(ConfigEntryBase entry)
    {
        return entry.Definition.Section + "/" + entry.Definition.Key;
    }

    private static bool IsNamed(ConfigEntryBase entry, string prefix)
    {
        return entry.Definition.Key.StartsWith(prefix, StringComparison.Ordinal);
    }

    private static bool IsAdminOnly(ConfigEntryBase entry)
    {
        return entry.Description.Tags.Any(t => t is AdminOnlyTag);
    }

    /// ServerSync's own tag has a "ReadOnly" member (the one the KY hub reads to lock the entry for non-admins).
    private static bool IsSynced(ConfigEntryBase entry)
    {
        return entry.Description.Tags.Any(t =>
            t != null && (t.GetType().GetField("ReadOnly") != null || t.GetType().GetProperty("ReadOnly") != null));
    }

    /// The local player exists once a world is loaded.
    internal static string World_PlayerPresent()
    {
        Player p = Player.m_localPlayer;
        return p != null
            ? "PASS: " + p.GetPlayerName() + " at " + p.transform.position.ToString("F1", CultureInfo.InvariantCulture)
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
