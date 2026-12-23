// ClientConfig.cs - The settings that are read by the player's game, bound once into these fields: the ...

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
internal static class ClientConfig
{
    private const double LogSeconds = 2d;
    private const int MediumHeight = 540;
    private const int MediumWidth = 960;
    private const int FullTurnDegrees = 360;
    private const int SmallWidth = 640;
    private const int TinyHeight = 270;
    private const int TinyWidth = 480;

    internal const string ChatSection = "Chat";
    internal const string ScreenshotsSection = "Screenshots";
    internal const string PlayerDeathsSection = "Player Deaths";

    // [Chat]
    internal static ConfigEntry<bool> ChatEnabled { get; set; }

    internal static ConfigEntry<int> ChatMaxMessageLength { get; set; }

    // [Screenshots]
    internal static ConfigEntry<bool> ScreenshotServerEnabled { get; set; }
    internal static ConfigEntry<string> ScreenshotWebhookUrl { get; set; }
    internal static ConfigEntry<bool> ScreenshotEnabled { get; set; }
    internal static ConfigEntry<KeyboardShortcut> ScreenshotKey { get; set; }
    internal static ConfigEntry<KeyboardShortcut> ScreenshotHudHiddenKey { get; set; }
    internal static ConfigEntry<KeyboardShortcut> ScreenshotHudPlayerHiddenKey { get; set; }

    /// Gamepad combos (KydlCore D-177) for the three screenshot kinds.
    internal static KyPadCombo ScreenshotPad { get; set; }

    internal static KyPadCombo ScreenshotHudPad { get; set; }
    internal static KyPadCombo ScreenshotBarePad { get; set; }

    internal static ConfigEntry<bool> IncludeScreenshotPlayerName { get; set; }

    /// <summary>Webhook of the screenshots without HUD; empty = the global screenshot webhook is used.</summary>
    internal static ConfigEntry<string> ScreenshotHudHiddenWebhookUrl { get; set; }

    /// <summary>
    ///     Webhook of the screenshots without HUD and player; empty = the global screenshot webhook is used.
    /// </summary>
    internal static ConfigEntry<string> ScreenshotHudPlayerHiddenWebhookUrl { get; set; }

    internal static ConfigEntry<bool> ScreenshotNormalEnabled { get; set; }
    internal static ConfigEntry<bool> ScreenshotHudHiddenEnabled { get; set; }
    internal static ConfigEntry<bool> ScreenshotHudPlayerHiddenEnabled { get; set; }

    // [Player Deaths]
    internal static ConfigEntry<bool> DeathServerEnabled { get; set; }
    internal static ConfigEntry<string> DeathVideoWebhookUrl { get; set; }
    internal static ConfigEntry<bool> DeathEnabled { get; set; }
    internal static ConfigEntry<bool> DeathVideoEnabled { get; set; }
    internal static ConfigEntry<int> DeathVideoFps { get; set; }
    internal static ConfigEntry<string> DeathVideoResolution { get; set; }
    internal static ConfigEntry<int> DeathVideoPreDuration { get; set; }
    internal static ConfigEntry<int> DeathVideoPostDuration { get; set; }
    internal static ConfigEntry<bool> DeathCameraEnabled { get; set; }
    internal static ConfigEntry<float> DeathCameraHeight { get; set; }
    internal static ConfigEntry<bool> DeathCameraLookAtKiller { get; set; }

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
            ModLog.Every("ClientConfig.ScreenshotWebhookFor", LogSeconds,
                $"ClientConfig.ScreenshotWebhookFor(mode={mode})");
        }

        ConfigEntry<string> own;
        switch (mode)
        {
            case ScreenshotMode.HudHidden:
                own = ScreenshotHudHiddenWebhookUrl;
                break;
            case ScreenshotMode.HudAndPlayerHidden:
                own = ScreenshotHudPlayerHiddenWebhookUrl;
                break;
            default:
                own = null;
                break;
        }

        if (own != null && !string.IsNullOrWhiteSpace(own.Value))
        {
            string screenshotWebhookFor = own.Value.Trim();
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientConfig.ScreenshotWebhookFor:80", LogSeconds,
                    $"ClientConfig.ScreenshotWebhookFor: own webhook set={screenshotWebhookFor.Length > 0}");
            }

            return screenshotWebhookFor;
        }

        {
            string screenshotWebhookForResult = (ScreenshotWebhookUrl.Value ?? string.Empty).Trim();
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientConfig.ScreenshotWebhookFor:82", LogSeconds,
                    $"ClientConfig.ScreenshotWebhookFor: shared webhook set={screenshotWebhookForResult.Length > 0}");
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
            ModLog.Every("ClientConfig.ScreenshotKindActive", LogSeconds,
                $"ClientConfig.ScreenshotKindActive(mode={mode})");
        }

        if (!ScreenshotsActive)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientConfig.ScreenshotKindActive:93", LogSeconds,
                    $"ClientConfig.ScreenshotKindActive: returns false (line 93) - inputs (mode={mode})");
            }

            return false;
        }

        ConfigEntry<bool> kind;
        switch (mode)
        {
            case ScreenshotMode.HudHidden:
                kind = ScreenshotHudHiddenEnabled;
                break;
            case ScreenshotMode.HudAndPlayerHidden:
                kind = ScreenshotHudPlayerHiddenEnabled;
                break;
            default:
                kind = ScreenshotNormalEnabled;
                break;
        }

        {
            bool screenshotKindActive = kind.Value && ScreenshotWebhookFor(mode).Length > 0;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientConfig.ScreenshotKindActive:99", LogSeconds,
                    $"ClientConfig.ScreenshotKindActive: returns {screenshotKindActive} (line 99)");
            }

            return screenshotKindActive;
        }
    }


    internal static bool TryGetDeathResolution(out int width, out int height)
    {
        width = MediumWidth;
        height = MediumHeight;

        string value = DeathVideoResolution.Value;
        if (value == "480x270")
        {
            width = TinyWidth;
            height = TinyHeight;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientConfig.TryGetDeathResolution:127", LogSeconds,
                        $"ClientConfig.TryGetDeathResolution: returns true (line 127) - when value == '480x270': " +
                        $"value={value}");
                }

                return true;
            }
        }

        if (value == "640x360")
        {
            width = SmallWidth;
            height = FullTurnDegrees;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientConfig.TryGetDeathResolution:128", LogSeconds,
                        $"ClientConfig.TryGetDeathResolution: returns true (line 128) - when value == '640x360': " +
                        $"value={value}");
                }

                return true;
            }
        }

        if (value == "960x540")
        {
            width = MediumWidth;
            height = MediumHeight;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientConfig.TryGetDeathResolution:129", LogSeconds,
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
                ModLog.Every("ClientConfig.TryGetDeathResolution:132", LogSeconds,
                    $"ClientConfig.TryGetDeathResolution: returns true (line 132) - returns {true}");
            }

            return true;
        }
    }
}
