// SyncedConfig.cs - ServerSync wiring for the settings that are synced from the server (every "Server - ...

using BepInEx.Configuration;
using KydlCore.Common;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Core;
using KydlCore.ServerSync;

namespace ValheimDiscordRelay.Configuration;

// ServerSync wiring for the settings that are synced from the server (every "Server - ..." setting the players need).
//
// ServerSync mirrors the server's values to every connected client, and lets a change made in-game (Configuration
// Manager, F1) flow back to the server, which saves it to its own ValheimDiscordRelay.cfg and re-broadcasts it.
//
// Only the "Server - ..." settings go through this class. The "Client - ..." settings are plain ModSettings.File.Bind
// entries: each player keeps their own and ServerSync never touches them.
internal static class SyncedConfig
{
    // Identifies this mod's sync channel on the wire (RPC name + version check). Never change it after release: old and
    // new builds would stop talking.
    internal const string SyncName = ValheimDiscordRelayPlugin.ModGuid;

    // Registered through KydlCore's KyNetwork (the ServerSync inside KydlCore; the version rule below is this mod's own).
    // ClientOnly: ModRequired stays false, so a player who HAS this mod can join a server that does not have it. The
    // server decides instead, with RequireExactVersion (switched on by Server.VersionEnforcement when this game is a
    // server and [Admin] Server - Require Same Version is on). MinimumRequiredVersion is intentionally left unset (the
    // check is "exactly this version" and only when the admin asks for it), so the equal-versions default of
    // KyNetwork is cleared here.
    internal static readonly ConfigSync Sync = CreateSync();

    private static ConfigSync CreateSync()
    {
        ConfigSync sync = KyNetwork.Register(SyncName, "Valheim Discord Relay", ValheimDiscordRelayPlugin.ModVersion,
            KyNetworkLevel.ClientOnly);
        sync.MinimumRequiredVersion = null;
        sync.RequireExactVersion = false;
        ModLog.Verbose(
            $"SyncedConfig.CreateSync: returns {sync.Name} {sync.CurrentVersion} (required on every player: " +
            $"{sync.ModRequired}, exact version: {sync.RequireExactVersion})");
        return sync;
    }


    // Binds a setting in the shared config file AND registers it with ServerSync. Everything bound through here is sent
    // to every connected player, so never use it for webhook URLs only the server uses - use ModSettings.File.Bind for
    // those. (Webhook URLs the clients upload to are bound here on purpose: the admin sets them once on the server and
    // every client receives them.)
    internal static ConfigEntry<T> Bind<T>(string section, string key, T defaultValue, ConfigDescription description)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"SyncedConfig.Bind(section={section}, key={key}, defaultValue={defaultValue}, " +
                $"description={description})");
        }

        ConfigEntry<T> entry = ModSettings.File.Bind(section, key, defaultValue, description);
        Sync.AddConfigEntry(entry);
        {
            ConfigEntry<T> bind = entry;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"SyncedConfig.Bind: returns {bind} (line 51)");
            }

            return bind;
        }
    }

    internal static ConfigEntry<T> Bind<T>(string section, string key, T defaultValue, string description)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"SyncedConfig.Bind(section={section}, key={key}, defaultValue={defaultValue}, " +
                $"description={description})");
        }

        {
            ConfigEntry<T> bind = Bind(section, key, defaultValue, new ConfigDescription(description));
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"SyncedConfig.Bind: returns {bind} (line 57)");
            }

            return bind;
        }
    }

    // Like Bind, but this setting controls whether the synced settings are admin-only. ServerSync allows exactly one
    // such entry.
    internal static ConfigEntry<bool> BindLock(string section, string key, bool defaultValue, string description)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"SyncedConfig.BindLock(section={section}, key={key}, defaultValue={defaultValue}, " +
                $"description={description})");
        }

        ConfigEntry<bool> entry = ModSettings.File.Bind(section, key, defaultValue, new ConfigDescription(description));
        Sync.AddLockingConfigEntry(entry);
        {
            ConfigEntry<bool> bindLock = entry;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"SyncedConfig.BindLock: returns {bindLock} (line 67)");
            }

            return bindLock;
        }
    }
}
