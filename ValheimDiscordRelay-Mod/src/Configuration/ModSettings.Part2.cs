// ModSettings.Part2.cs - more members of ModSettings (class split: no class over 500 lines)

using System;
using BepInEx.Configuration;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Configuration;

internal static partial class ModSettings
{
    // ---- [Player Notifications]
    // ----------------------------------------------------------------------------------------------
    private static void BindPlayerNotifications(ConfigFile c)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ModSettings.BindPlayerNotifications(c={c})");
        }

        PlayerNotificationConfig.Enabled = SyncedConfig.Bind("General", "Enable Player Notifications",
            ConfigMigration.Old(c, "General", "Enable Player Notifications", "Player Notifications", "Enable"),
            "ON: Valheim's own arrival message (\"I have arrived!\") is intercepted and NOT sent to Discord. Instead " +
            "the mod posts " +
            "\"<name> has joined the world. Population: <n>. Good luck!\" and \"<name> had to leave us. Hope they " +
            "had fun. Population: <n>.\" " +
            "to this section's webhook. OFF: the game's arrival message is relayed like any other shout through the " +
            "normal chat webhook, " +
            "and no join/leave messages are posted. Synced from the server.");
        PlayerNotificationConfig.WebhookUrl = AdminOnly.Bind("Player Notifications", "Server - Webhook URL", "",
            "Discord webhook URL for the join/leave messages. Messages are sent as \"" +
            PlayerNotificationConfig.WebhookName + "\". Server-side only: players never receive it.");
        PlayerNotificationConfig.ArrivalAvatarUrl = SyncedConfig.Bind("Player Notifications",
            "Server - Arrival Avatar URL", "",
            "Image URL (http/https) used as the webhook icon for join messages. Leave empty to use the webhook's " +
            "default Discord icon. " +
            "Synced from the server; only admins can change it while Lock Configuration is on.");
        PlayerNotificationConfig.LeaveAvatarUrl = SyncedConfig.Bind("Player Notifications", "Server - Leave Avatar URL",
            "",
            "Image URL (http/https) used as the webhook icon for leave messages. Leave empty to use the webhook's " +
            "default Discord icon. " +
            "Synced from the server; only admins can change it while Lock Configuration is on.");
    }

    // ---- [Weekly Report]
    // -----------------------------------------------------------------------------------------------------
    private static void BindWeeklyReport(ConfigFile c)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ModSettings.BindWeeklyReport(c={c})");
        }

        ReportConfig.Enabled = SyncedConfig.Bind("General", "Enable Weekly Report",
            ConfigMigration.Old(c, "General", "Enable Weekly Report", "Weekly Report", "Enable"),
            "Collect weekly statistics (players joined, mob kills, deaths, boss kills, damage) and post them as one " +
            "embed " +
            "once a week. Synced from the server: turn off to disable the feature for every player.");
        ReportConfig.WebhookUrl = AdminOnly.Bind("Weekly Report", "Server - Webhook URL", "",
            "Discord webhook URL for the weekly report. Messages are sent as \"" + ReportConfig.WebhookName +
            "\". Server-side only: players never receive it.");
        ReportConfig.ReportDay = SyncedConfig.Bind("Weekly Report", "Server - Report Day", DayOfWeek.Sunday,
            "Day of the week the report is posted. Synced from the server; only admins can change it while [General] " +
            "Server - Lock Configuration is on.");
        ReportConfig.ReportTime = SyncedConfig.Bind("Weekly Report", "Server - Report Time", "20:00",
            "Time of day the report is posted, 24-hour HH:mm, in the SERVER's local time zone. Synced from the " +
            "server; only admins can change it while [General] Server - Lock Configuration is on.");
        ReportConfig.SendTestReport = SyncedConfig.Bind("Weekly Report", "Server - Send Test Report", false,
            "Debug helper. Set to true to post the report as it stands right now to the webhook, marked as a test. " +
            "Once set to true, the report is being sent and this option gets set to false instantly." +
            "It does not reset the statistics, and the setting turns itself back to false. " +
            "It fires when the setting changes (an admin in the KY hub, or a live config reload on the server) or at " +
            "the next server start. " +
            "Synced from the server; only admins can trigger it while [General] Server - Lock Configuration is on.");
        ReportConfig.WindowEnabled = SyncedConfig.Bind("Weekly Report", "Server - Window Enabled", true,
            "Let players open the in-game weekly report window, which shows the same numbers as the Discord report " +
            "as they stand " +
            "right now. Synced from the server: turn off to disable the window for every player. It has no effect on " +
            "the Discord report " +
            "or on what is collected. Only admins can change it while [General] Server - Lock Configuration is on.");
        ReportConfig.ClientEnabled = c.Bind("Weekly Report", "Client - Enabled", true,
            "Include this player in the weekly report: this game measures the kills and damage you deal and reports " +
            "your deaths to the server. " +
            "Turn off to opt out. (The server must also have [Weekly Report] Enable on.)");
        ReportConfig.WindowPad = KyPadCombo.Bind(c, "Weekly Report", "Client - Window Pad",
            "JoyLTrigger+JoyLBumper+JoyBack",
            "Gamepad combo (hold LT + LB, press Back): opens and closes the weekly report window (same as Client - " +
            "Window Key). None = off.");
        ReportConfig.WindowKey = c.Bind("Weekly Report", "Client - Window Key", new KeyboardShortcut(KeyCode.Home),
            "Key, or two keys pressed together, that open and close the in-game weekly report window. " +
            "Examples: Home, or F8 + LeftControl (hold both; the order you press them in does not matter). " +
            "Set to None to disable the hotkey. Escape also closes the window.");
        ReportConfig.WindowScale = c.Bind("Weekly Report", "Client - Window Scale", 0f, new ConfigDescription(
            "Size of the in-game weekly report window. 0 = automatic (follows your screen height: normal size at " +
            "1080p, " +
            "larger on taller screens). Otherwise 0.7 to 2.0, where 1.0 is the normal size.",
            new AcceptableValueRange<float>(0f, 2f)));
        ReportConfig.WindowStyle = c.Bind("Weekly Report", "Client - Window Style", ReportWindowStyle.Classic,
            "Look of the in-game weekly report window. Classic = the original flat look. Modern = rounded cards, " +
            "pill-shaped tabs, " +
            "a gold primary button, key hints in the footer and Valheim's own fonts. Only the look changes: the same " +
            "numbers, tabs, " +
            "keys and window size. It applies the next time the window opens. Each style has its own style sheet in " +
            "the config folder " +
            "(ValheimDiscordRelay.report.uss for Classic, ValheimDiscordRelay.report.modern.uss for Modern) that you " +
            "can edit.");
        ReportConfig.WindowWidth = c.Bind("Weekly Report", "Client - Window Width", 0f, new ConfigDescription(
            "Width of the in-game weekly report window, remembered between sessions. It is saved automatically when " +
            "you drag the " +
            "window's bottom-right corner, so there is normally no need to edit it. 0 = the default size. The window " +
            "is never " +
            "made narrower than its content needs. The unit is the window's own size before Client - Window Scale is " +
            "applied.",
            new AcceptableValueRange<float>(0f, 4000f)));
        ReportConfig.WindowHeight = c.Bind("Weekly Report", "Client - Window Height", 0f, new ConfigDescription(
            "Height of the in-game weekly report window, remembered between sessions. It is saved automatically when " +
            "you drag the " +
            "window's bottom-right corner, so there is normally no need to edit it. 0 = the default size. The window " +
            "is never " +
            "made lower than its content needs. The unit is the window's own size before Client - Window Scale is " +
            "applied.",
            new AcceptableValueRange<float>(0f, 4000f)));
    }
}
