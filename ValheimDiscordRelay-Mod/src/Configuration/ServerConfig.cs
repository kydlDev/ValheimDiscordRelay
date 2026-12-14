// ServerConfig.cs - The "Server - ..." settings of [Chat] and all of [Server Notifications], bound once ...

using System.Diagnostics.CodeAnalysis;
using BepInEx.Configuration;

namespace ValheimDiscordRelay.Configuration;

internal enum NameDisplayMode
{
    NameOnly = 0,
    NameWithNumber = 1,
    NameWithIdSuffix = 2
}

/// <summary>
///     The "Server - ..." settings of [Chat] and all of [Server Notifications], bound once into these fields. ([Chat]
///     "Client - ..." lives in ClientConfig, [Player Notifications] in PlayerNotificationConfig, [Weekly Report] in
///     Report/ReportConfig. SharedConfig.InitAll() calls everything in file order.)
/// </summary>
[SuppressMessage("Major Code Smell", "S2223:Non-constant static fields should not be visible",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class ServerConfig
{
    internal const string ChatSection = "Chat";
    internal const string ServerNotificationsSection = "Server Notifications";

    /// <summary>
    ///     Name shown as the sender of server up/down/restart messages (unless UseDiscordWebhookName is on).
    /// </summary>
    internal const string ServerNotificationsWebhookName = "Server notifications";

    // [Chat]
    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<string> WebhookUrl;
    internal static ConfigEntry<string> NormalWebhookUrl;
    internal static ConfigEntry<string> ShoutWebhookUrl;
    internal static ConfigEntry<int> MaxMessageLength;
    internal static ConfigEntry<NameDisplayMode> NameDisplay;
    internal static ConfigEntry<string> ShoutAnsi;
    internal static ConfigEntry<string> NormalAnsi;
    internal static ConfigEntry<int> QueueLimit;
    internal static ConfigEntry<int> SendIntervalMs;

    // [Server Notifications]
    internal static ConfigEntry<bool> ServerNotificationsEnabled;

    internal static ConfigEntry<string> ServerNotificationsWebhookUrl;
    internal static ConfigEntry<bool> UseDiscordWebhookName;
    internal static ConfigEntry<bool> ServerUpNotification;
    internal static ConfigEntry<bool> ServerDownNotification;
    internal static ConfigEntry<bool> ServerRestartNotification;
    internal static ConfigEntry<int> ServerRestartWindowSeconds;

    /// <summary>The chat relay is on: the mod is on and [Chat] Enable is on.</summary>
    internal static bool ChatOn => ModSettings.On && Enabled.Value;

    /// <summary>Server notifications are on: the mod is on and [Server Notifications] Enable is on.</summary>
    internal static bool ServerNotificationsOn => ModSettings.On && ServerNotificationsEnabled.Value;
}
