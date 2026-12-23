// PlayerNotificationConfig.cs - All [Player Notifications] settings, bound once into these fields by Init(). Every ...

using System;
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
internal static class PlayerNotificationConfig
{
    private const double LogSeconds = 2d;

    internal const string Section = "Player Notifications";

    /// <summary>Name shown as the sender of every join/leave message.</summary>
    internal const string WebhookName = "Player notifications";

    private static string _lastBadAvatarWarned;

    internal static ConfigEntry<bool> Enabled { get; set; }
    internal static ConfigEntry<string> WebhookUrl { get; set; }
    internal static ConfigEntry<string> ArrivalAvatarUrl { get; set; }
    internal static ConfigEntry<string> LeaveAvatarUrl { get; set; }

    /// <summary>Join/leave messages are on: the mod is on and [Player Notifications] Enable is on.</summary>
    internal static bool On => ModSettings.On && Enabled != null && Enabled.Value;


    /// <summary>
    ///     Returns the avatar to send with a join or leave message, or null to let Discord use the webhook's own icon.
    ///     Anything that is not an http/https URL is ignored (with one warning) rather than sent to Discord.
    /// </summary>
    /// <param name="arrival">True for a join message, false for a leave message.</param>
    internal static string AvatarFor(bool arrival)
    {
        ConfigEntry<string> entry = arrival ? ArrivalAvatarUrl : LeaveAvatarUrl;
        string value = entry == null || entry.Value == null ? string.Empty : entry.Value.Trim();
        bool usable = value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                      value.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        if (value.Length > 0 && !usable)
        {
            WarnBadAvatar(entry.Definition.Key, value);
        }

        string avatar = usable ? value : null;
        if (RuleLog.IsOn())
        {
            ModLog.Every("PlayerNotificationConfig.AvatarFor", LogSeconds,
                $"PlayerNotificationConfig.AvatarFor: arrival={arrival}: returns {avatar}");
        }

        return avatar;
    }

    private static void WarnBadAvatar(string key, string value)
    {
        bool isNew = !string.Equals(_lastBadAvatarWarned, value, StringComparison.Ordinal);
        if (isNew)
        {
            _lastBadAvatarWarned = value;
            RelayDiagnostics.Warning("[PlayerNotifications] " + key +
                                     " is not an http/https URL; using the webhook's default icon.");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("PlayerNotificationConfig.WarnBadAvatar", LogSeconds,
                $"PlayerNotificationConfig.WarnBadAvatar: key={key}, value={value}, new={isNew}");
        }
    }
}
