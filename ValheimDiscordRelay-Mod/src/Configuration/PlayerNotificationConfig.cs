// PlayerNotificationConfig.cs - All [Player Notifications] settings, bound once into these fields by Init(). Every ...

using System;
using System.Diagnostics.CodeAnalysis;
using BepInEx.Configuration;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Configuration;

/// <summary>
///     All [Player Notifications] settings, bound once into these fields by Init(). Every setting here is a "Server -
///     ..." setting (there is nothing to configure per player). Synced from the server (admin-controlled through
///     ServerSync, same lock as the [Chat] settings): Enabled, Arrival Avatar URL, Leave Avatar URL. Local to the
///     server: Webhook URL (secret - never synced). Enabled is synced because the CLIENT needs it: the client is the
///     one that sees Valheim's own "I have arrived!" shout, and it must know whether to drop that shout (the mod posts
///     its own join message instead) or relay it like any other shout (this feature is off).
/// </summary>
[SuppressMessage("Major Code Smell", "S3995",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S2223:Non-constant static fields should not be visible",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class PlayerNotificationConfig
{
    private const double Number2 = 2d;

    internal const string Section = "Player Notifications";

    /// <summary>Name shown as the sender of every join/leave message.</summary>
    internal const string WebhookName = "Player notifications";

    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<string> WebhookUrl;
    internal static ConfigEntry<string> ArrivalAvatarUrl;
    internal static ConfigEntry<string> LeaveAvatarUrl;

    private static string _lastBadAvatarWarned;

    /// <summary>Join/leave messages are on: the mod is on and [Player Notifications] Enable is on.</summary>
    internal static bool On => ModSettings.On && Enabled != null && Enabled.Value;


    /// <summary>
    ///     Returns the avatar to send with a join or leave message, or null to let Discord use the webhook's own icon.
    ///     Anything that is not an http/https URL is ignored (with one warning) rather than sent to Discord.
    /// </summary>
    /// <param name="arrival">True for a join message, false for a leave message.</param>
    internal static string GetAvatarUrl(bool arrival)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("PlayerNotificationConfig.GetAvatarUrl", Number2,
                $"PlayerNotificationConfig.GetAvatarUrl(arrival={arrival})");
        }

        ConfigEntry<string> entry = arrival ? ArrivalAvatarUrl : LeaveAvatarUrl;
        if (entry == null || string.IsNullOrWhiteSpace(entry.Value))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("PlayerNotificationConfig.GetAvatarUrl:48", Number2,
                    $"PlayerNotificationConfig.GetAvatarUrl: returns null (line 48) - inputs (arrival={arrival})");
            }

            return null;
        }

        string value = entry.Value.Trim();
        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            string getAvatarUrl = value;
            if (RuleLog.IsOn())
            {
                ModLog.Every("PlayerNotificationConfig.GetAvatarUrl:53", Number2,
                    $"PlayerNotificationConfig.GetAvatarUrl: returns {getAvatarUrl} (line 53)");
            }

            return getAvatarUrl;
        }

        if (!string.Equals(_lastBadAvatarWarned, value, StringComparison.Ordinal))
        {
            _lastBadAvatarWarned = value;
            RelayDiagnostics.Warning("[PlayerNotifications] " + entry.Definition.Key +
                                     " is not an http/https URL; using the webhook's default icon.");
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("PlayerNotificationConfig.GetAvatarUrl:61", Number2,
                    $"PlayerNotificationConfig.GetAvatarUrl: returns null (line 61) - inputs (arrival={arrival})");
            }

            return null;
        }
    }
}
