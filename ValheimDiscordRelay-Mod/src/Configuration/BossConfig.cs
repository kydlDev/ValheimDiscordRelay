// BossConfig.cs - All [Boss Death] settings, bound once into these fields by Init(). "Server - ..." ...

using System;
using System.Diagnostics.CodeAnalysis;
using BepInEx.Configuration;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Configuration;

/// <summary>
///     All [Boss Death] settings, bound once into these fields by Init(). "Server - ..." settings, synced
///     (admin-controlled through ServerSync, same lock as the [Chat] settings): Enabled, Webhook URL, Webhook Username,
///     Video Source. "Client - ..." settings, local to each player's game: Enabled (this player takes part in boss
///     damage tracking and boss videos) and the video settings. The server reads Webhook URL to post the embed; the
///     client that owns the boss when it dies reads the same value to upload the video. The admin sets it once on the
///     server and every client receives it.
/// </summary>
[SuppressMessage("Major Code Smell", "S2223:Non-constant static fields should not be visible",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class BossConfig
{
    private const int FullTurnDegrees = 360;
    private const int Number640 = 640;
    private const int Number270 = 270;
    private const int Number480 = 480;
    private const int Number540 = 540;
    private const int Number960 = 960;
    private const double Number2 = 2d;

    internal const string Section = "Boss Death";

    /// <summary>Video Source value: the player whose game owns the boss when it dies records the video.</summary>
    internal const string VideoSourceOwner = "Boss Owner";

    /// <summary>Video Source value: the player who landed the last hit records the video.</summary>
    internal const string VideoSourceLastAttacker = "Last Attacker";

    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<bool> ClientEnabled;

    /// <summary>Say the boss death in the in-game chat (needs no webhook).</summary>
    internal static ConfigEntry<bool> GameChatEnabled;

    internal static ConfigEntry<string> WebhookUrl;
    internal static ConfigEntry<string> WebhookUsername;
    internal static ConfigEntry<string> VideoSource;

    internal static ConfigEntry<bool> VideoEnabled;
    internal static ConfigEntry<int> VideoFps;
    internal static ConfigEntry<string> VideoResolution;
    internal static ConfigEntry<int> VideoPreDuration;
    internal static ConfigEntry<int> VideoPostDuration;

    /// <summary>Boss announcements are on: the mod is on and [Boss Death] Enable is on.</summary>
    internal static bool On => ModSettings.On && Enabled != null && Enabled.Value;

    /// <summary>This player takes part: <see cref="On" /> and [Boss Death] Client - Enabled is on.</summary>
    internal static bool ClientOn => On && ClientEnabled.Value;


    /// <summary>True when the admin chose "Last Attacker" as the boss video source.</summary>
    internal static bool UseLastAttackerVideo =>
        VideoSource != null &&
        string.Equals(VideoSource.Value, VideoSourceLastAttacker, StringComparison.OrdinalIgnoreCase);

    internal static void GetVideoResolution(out int width, out int height)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossConfig.GetVideoResolution", Number2,
                $"BossConfig.GetVideoResolution: setting '{VideoResolution.Value}'");
        }

        width = Number960;
        height = Number540;

        string value = VideoResolution.Value;
        if (value == "480x270")
        {
            width = Number480;
            height = Number270;
        }
        else if (value == "640x360")
        {
            width = Number640;
            height = FullTurnDegrees;
        }
        else
        {
            // nothing else to do for this case
        }
    }
}
