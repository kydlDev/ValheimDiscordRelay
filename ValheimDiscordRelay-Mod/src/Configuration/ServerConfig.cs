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
internal static class ServerConfig
{
    internal const string ChatSection = "Chat";
    internal const string ServerNotificationsSection = "Server Notifications";

    /// <summary>
    ///     Name shown as the sender of server up/down/restart messages (unless UseDiscordWebhookName is on).
    /// </summary>
    internal const string ServerNotificationsWebhookName = "Server notifications";

    // [Chat]
    internal static ConfigEntry<bool> Enabled { get; set; }
    internal static ConfigEntry<string> WebhookUrl { get; set; }
    internal static ConfigEntry<string> NormalWebhookUrl { get; set; }
    internal static ConfigEntry<string> ShoutWebhookUrl { get; set; }
    internal static ConfigEntry<int> MaxMessageLength { get; set; }
    internal static ConfigEntry<NameDisplayMode> NameDisplay { get; set; }
    internal static ConfigEntry<string> ShoutAnsi { get; set; }
    internal static ConfigEntry<string> NormalAnsi { get; set; }
    internal static ConfigEntry<int> QueueLimit { get; set; }
    internal static ConfigEntry<int> SendIntervalMs { get; set; }

    // [Server Notifications]
    internal static ConfigEntry<bool> ServerNotificationsEnabled { get; set; }

    internal static ConfigEntry<string> ServerNotificationsWebhookUrl { get; set; }
    internal static ConfigEntry<bool> UseDiscordWebhookName { get; set; }
    internal static ConfigEntry<bool> ServerUpNotification { get; set; }
    internal static ConfigEntry<bool> ServerDownNotification { get; set; }
    internal static ConfigEntry<bool> ServerRestartNotification { get; set; }
    internal static ConfigEntry<int> ServerRestartWindowSeconds { get; set; }

    /// <summary>The chat relay is on: the mod is on and [Chat] Enable is on.</summary>
    internal static bool ChatOn => ModSettings.On && Enabled.Value;

    /// <summary>Server notifications are on: the mod is on and [Server Notifications] Enable is on.</summary>
    internal static bool ServerNotificationsOn => ModSettings.On && ServerNotificationsEnabled.Value;
}
