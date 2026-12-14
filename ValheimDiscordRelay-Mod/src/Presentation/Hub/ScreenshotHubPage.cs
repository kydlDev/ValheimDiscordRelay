// ScreenshotHubPage.cs - The "Take a screenshot now" panel at the TOP of the mod's "Screenshots" tab in the KY ...

using System;
using System.Diagnostics.CodeAnalysis;
using BepInEx.Configuration;
using KydlCore.Common;
using KydlCore.Features.Hub.Contracts;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Screenshots.Infrastructure;
using ValheimDiscordRelay.Shared;
using ClientCaptureService = ValheimDiscordRelay.Shared.Capture.ClientCaptureService;

namespace ValheimDiscordRelay.Presentation.Hub;

/// <summary>
///     The "Take a screenshot now" panel at the TOP of the mod's "Screenshots" tab in the KY hub (F6), above the
///     [Screenshots] config entries (user, 2026-11-17: there were two Screenshots tabs, the buttons and the config
///     category; now it is one tab). One button per kind of screenshot. A button closes the hub, waits for it to
///     disappear and then takes the screenshot exactly like its key does.
/// </summary>
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
internal static class ScreenshotHubPage
{
    private const double Number2 = 2d;

    private const string SettingsTabId = "settings";

    /// <summary>
    ///     The config category whose F6 tab gets the panel (the tab is named like the [Screenshots] section).
    /// </summary>
    internal const string ScreenshotsGroup = "Screenshots";

    /// <summary>How long after closing the hub the capture starts, so the window is not in the picture.</summary>
    private const float HubCloseDelaySeconds = 0.5f;

    /// <summary>
    ///     Registers the Settings tab (KydlCore splits it into one tab per config category) and the screenshot panel at
    ///     the top of its Screenshots tab.
    /// </summary>
    internal static void Register(string modGuid, ConfigFile config, ClientCaptureService service)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenshotHubPage.Register", Number2,
                $"ScreenshotHubPage.Register(modGuid={modGuid}, config={config}, service={service})");
        }

        KyHub.AddTab(modGuid, SettingsTabId, "Settings", () => KyHub.ConfigEntries(config));
        bool panel = KyHub.SetGroupPage(modGuid, ScreenshotsGroup, () => Build(service));
        RelayDiagnostics.Debug(
            "[Screenshot] Registered the Settings tab and the screenshot panel at the top of the Screenshots tab in " +
            "the KY hub (" +
            (panel ? "ok" : "FAILED") + ").");
    }

    private static KyPage Build(ClientCaptureService service)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenshotHubPage.Build", Number2, $"ScreenshotHubPage.Build(service={service})");
        }

        bool normal = ClientConfig.ScreenshotKindActive(ScreenshotMode.Normal);
        bool hud = ClientConfig.ScreenshotKindActive(ScreenshotMode.HudHidden);
        bool both = ClientConfig.ScreenshotKindActive(ScreenshotMode.HudAndPlayerHidden);
        string normalKey = KeyText(ClientConfig.ScreenshotKey.Value);
        string hudKey = KeyText(ClientConfig.ScreenshotHudHiddenKey.Value);
        string bothKey = KeyText(ClientConfig.ScreenshotHudPlayerHiddenKey.Value);

        var page = new KyPage
        {
            State = normal + "|" + hud + "|" + both + "|" + normalKey + "|" + hudKey + "|" + bothKey
        };
        KySection section = page.Section("Take a screenshot now");

        if (!normal && !hud && !both)
        {
            section.Note(
                "No screenshot kind is available: screenshots are switched off (the server's [Screenshots] Enable, " +
                "or your own [Screenshots] Client - Enabled and the three Client - ... Enabled switches), or no " +
                "webhook is set.");
            {
                KyPage build = page;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ScreenshotHubPage.Build:52", Number2,
                        $"ScreenshotHubPage.Build: returns {build} (line 52)");
                }

                return build;
            }
        }

        section.Note(Loc.T("vdr_shot_note"));

        if (normal)
        {
            section.Button(Loc.T("vdr_shot_hud", normalKey), () => Press(service, ScreenshotMode.Normal));
        }

        if (hud)
        {
            section.Button(Loc.T("vdr_shot_nohud", hudKey), () => Press(service, ScreenshotMode.HudHidden));
        }

        if (both)
        {
            section.Button(Loc.T("vdr_shot_nohud_noplayer", bothKey),
                () => Press(service, ScreenshotMode.HudAndPlayerHidden));
        }

        {
            KyPage buildResult = page;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenshotHubPage.Build:66", Number2,
                    $"ScreenshotHubPage.Build: returns {buildResult} (line 66)");
            }

            return buildResult;
        }
    }

    /// <summary>How many buttons the page shows right now (read by the TestLab hooks).</summary>
    internal static int VisibleButtonCount(ClientCaptureService service)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ScreenshotHubPage.VisibleButtonCount(service={service})");
        }

        int count = 0;
        foreach (KySection section in Build(service).Sections)
        {
            foreach (KyRow row in section.Rows)
            {
                if (row is KyButtonRow)
                {
                    count++;
                }
            }
        }

        {
            int visibleButtonCount = count;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ScreenshotHubPage.VisibleButtonCount: returns {visibleButtonCount} (line 83)");
            }

            return visibleButtonCount;
        }
    }

    /// <summary>
    ///     What a button does: closes the hub, then takes the screenshot after a short delay. Also called by the
    ///     TestLab hook.
    /// </summary>
    internal static void Press(ClientCaptureService service, ScreenshotMode mode)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenshotHubPage.Press", Number2,
                $"ScreenshotHubPage.Press(service={service}, mode={mode})");
        }

        try
        {
            KyHub.Close();
            service.RequestScreenshot(mode, HubCloseDelaySeconds);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ScreenshotHubPage.94: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Screenshot button (" + mode + ") failed.", ex);
        }
    }

    private static string KeyText(KeyboardShortcut shortcut)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenshotHubPage.KeyText", Number2, $"ScreenshotHubPage.KeyText(shortcut={shortcut})");
        }

        {
            string keyText = shortcut.MainKey == KeyCode.None ? "no key" : shortcut.ToString();
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenshotHubPage.KeyText:103", Number2,
                    $"ScreenshotHubPage.KeyText: returns {keyText} (line 103)");
            }

            return keyText;
        }
    }
}
