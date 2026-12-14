// ClientConfig.cs - The settings that are read by the player's game, bound once into these fields: the ...

using System.Diagnostics.CodeAnalysis;
using BepInEx.Configuration;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Screenshots.Infrastructure;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Configuration;

/// <summary>
///     The settings that are read by the player's game, bound once into these fields: the "Client - ..." settings of
///     [Chat], and all of [Screenshots] and [Player Deaths]. Key naming: "Server - ..." entries are set by the admin on
///     the server (bound through SyncedConfig, so every player receives the server's value); "Client - ..." entries are
///     each player's own setting. There is no single master switch any more. Every category has its own "Server -
///     Enabled" (admin, for everyone) and "Client - Enabled" (the player, for their own game); a feature runs only when
///     both are on.
/// </summary>
[SuppressMessage("Major Code Smell", "S3358:Ternary operators should not be nested",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S2223:Non-constant static fields should not be visible",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class ClientConfig
{
    private const double Number2 = 2d;
    private const int Number540 = 540;
    private const int Number960 = 960;
    private const int FullTurnDegrees = 360;
    private const int Number640 = 640;
    private const int Number270 = 270;
    private const int Number480 = 480;

    internal const string ChatSection = "Chat";
    internal const string ScreenshotsSection = "Screenshots";
    internal const string PlayerDeathsSection = "Player Deaths";

    // [Chat]
    internal static ConfigEntry<bool> ChatEnabled;

    internal static ConfigEntry<int> ChatMaxMessageLength;

    // [Screenshots]
    internal static ConfigEntry<bool> ScreenshotServerEnabled;
    internal static ConfigEntry<string> ScreenshotWebhookUrl;
    internal static ConfigEntry<bool> ScreenshotEnabled;
    internal static ConfigEntry<KeyboardShortcut> ScreenshotKey;
    internal static ConfigEntry<KeyboardShortcut> ScreenshotHudHiddenKey;
    internal static ConfigEntry<KeyboardShortcut> ScreenshotHudPlayerHiddenKey;

    /// Gamepad combos (KydlCore D-177) for the three screenshot kinds.
    internal static KyPadCombo ScreenshotPad, ScreenshotHudPad, ScreenshotBarePad;

    internal static ConfigEntry<bool> IncludeScreenshotPlayerName;

    /// <summary>Webhook of the screenshots without HUD; empty = the global screenshot webhook is used.</summary>
    internal static ConfigEntry<string> ScreenshotHudHiddenWebhookUrl;

    /// <summary>
    ///     Webhook of the screenshots without HUD and player; empty = the global screenshot webhook is used.
    /// </summary>
    internal static ConfigEntry<string> ScreenshotHudPlayerHiddenWebhookUrl;

    internal static ConfigEntry<bool> ScreenshotNormalEnabled;
    internal static ConfigEntry<bool> ScreenshotHudHiddenEnabled;
    internal static ConfigEntry<bool> ScreenshotHudPlayerHiddenEnabled;

    // [Player Deaths]
    internal static ConfigEntry<bool> DeathServerEnabled;
    internal static ConfigEntry<string> DeathVideoWebhookUrl;
    internal static ConfigEntry<bool> DeathEnabled;
    internal static ConfigEntry<bool> DeathVideoEnabled;
    internal static ConfigEntry<int> DeathVideoFps;
    internal static ConfigEntry<string> DeathVideoResolution;
    internal static ConfigEntry<int> DeathVideoPreDuration;
    internal static ConfigEntry<int> DeathVideoPostDuration;
    internal static ConfigEntry<bool> DeathCameraEnabled;
    internal static ConfigEntry<float> DeathCameraHeight;
    internal static ConfigEntry<bool> DeathCameraLookAtKiller;

    /// <summary>The player's chat goes to the server: the mod is on and [Chat] Client - Enabled is on.</summary>
    internal static bool ChatOn => ModSettings.On && ChatEnabled.Value;

    /// <summary>True when manual screenshots are on for this player (admin and player switches both on).</summary>
    internal static bool ScreenshotsActive =>
        ModSettings.On && ScreenshotServerEnabled.Value && ScreenshotEnabled.Value;

    /// <summary>True when the in-game death shout and the Discord death message are on for this player.</summary>
    internal static bool DeathsActive => ModSettings.On && DeathServerEnabled.Value && DeathEnabled.Value;

    /// <summary>
    ///     True when this game records death videos, i.e. keeps the rolling frame buffer running. The boss death video
    ///     reuses those frames while this is true.
    /// </summary>
    internal static bool DeathVideoActive => DeathsActive && DeathVideoEnabled.Value;

    /// <summary>
    ///     The webhook a screenshot of this kind goes to (trimmed; empty when none is set): the kind's own webhook,
    ///     else the global screenshot webhook (the normal kind always uses the global one).
    /// </summary>
    internal static string ScreenshotWebhookFor(ScreenshotMode mode)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientConfig.ScreenshotWebhookFor", Number2,
                $"ClientConfig.ScreenshotWebhookFor(mode={mode})");
        }

        ConfigEntry<string> own = mode == ScreenshotMode.HudHidden ? ScreenshotHudHiddenWebhookUrl
            : mode == ScreenshotMode.HudAndPlayerHidden ? ScreenshotHudPlayerHiddenWebhookUrl
            : null;

        if (own != null && !string.IsNullOrWhiteSpace(own.Value))
        {
            string screenshotWebhookFor = own.Value.Trim();
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientConfig.ScreenshotWebhookFor:80", Number2,
                    $"ClientConfig.ScreenshotWebhookFor: returns {screenshotWebhookFor} (line 80)");
            }

            return screenshotWebhookFor;
        }

        {
            string screenshotWebhookForResult = (ScreenshotWebhookUrl.Value ?? string.Empty).Trim();
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientConfig.ScreenshotWebhookFor:82", Number2,
                    $"ClientConfig.ScreenshotWebhookFor: returns {screenshotWebhookForResult} (line 82)");
            }

            return screenshotWebhookForResult;
        }
    }

    /// <summary>
    ///     True when this kind of screenshot can be taken: screenshots are on (server and player), this kind is not
    ///     switched off by the player and a webhook exists for it. The F6 button of a kind that is not active is not
    ///     shown.
    /// </summary>
    internal static bool ScreenshotKindActive(ScreenshotMode mode)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientConfig.ScreenshotKindActive", Number2,
                $"ClientConfig.ScreenshotKindActive(mode={mode})");
        }

        if (!ScreenshotsActive)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientConfig.ScreenshotKindActive:93", Number2,
                    $"ClientConfig.ScreenshotKindActive: returns false (line 93) - inputs (mode={mode})");
            }

            return false;
        }

        ConfigEntry<bool> kind = mode == ScreenshotMode.HudHidden ? ScreenshotHudHiddenEnabled
            : mode == ScreenshotMode.HudAndPlayerHidden ? ScreenshotHudPlayerHiddenEnabled
            : ScreenshotNormalEnabled;

        {
            bool screenshotKindActive = kind.Value && ScreenshotWebhookFor(mode).Length > 0;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientConfig.ScreenshotKindActive:99", Number2,
                    $"ClientConfig.ScreenshotKindActive: returns {screenshotKindActive} (line 99)");
            }

            return screenshotKindActive;
        }
    }


    internal static bool TryGetDeathResolution(out int width, out int height)
    {
        width = Number960;
        height = Number540;

        string value = DeathVideoResolution.Value;
        if (value == "480x270")
        {
            width = Number480;
            height = Number270;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientConfig.TryGetDeathResolution:127", Number2,
                        $"ClientConfig.TryGetDeathResolution: returns true (line 127) - when value == '480x270': " +
                        $"value={value}");
                }

                return true;
            }
        }

        if (value == "640x360")
        {
            width = Number640;
            height = FullTurnDegrees;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientConfig.TryGetDeathResolution:128", Number2,
                        $"ClientConfig.TryGetDeathResolution: returns true (line 128) - when value == '640x360': " +
                        $"value={value}");
                }

                return true;
            }
        }

        if (value == "960x540")
        {
            width = Number960;
            height = Number540;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientConfig.TryGetDeathResolution:129", Number2,
                        $"ClientConfig.TryGetDeathResolution: returns true (line 129) - when value == '960x540': " +
                        $"value={value}");
                }

                return true;
            }
        }

        RelayDiagnostics.Warning("Unknown [Player Deaths] Client - Video Resolution '" + value + "'; using 960x540.");
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientConfig.TryGetDeathResolution:132", Number2,
                    $"ClientConfig.TryGetDeathResolution: returns true (line 132) - returns {true}");
            }

            return true;
        }
    }
}
