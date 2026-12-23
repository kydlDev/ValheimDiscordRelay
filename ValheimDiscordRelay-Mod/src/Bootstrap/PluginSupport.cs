// PluginSupport.cs - The start-up wiring, the per-frame ticks and the log lines of the plugin, kept out of the plugin

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx.Configuration;
using HarmonyLib;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Features.PlayerNotifications.Infrastructure;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;
using ValheimDiscordRelay.Integrations.Harmony;
using ValheimDiscordRelay.Presentation.Report;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Bootstrap;

/// <summary>
///     What <see cref="ValheimDiscordRelayPlugin" /> hands off so that the plugin itself only wires its own parts
///     together: the server side start-up, applying the Harmony patches, the per-frame ticks and the start-up log
///     lines.
/// </summary>
internal static class PluginSupport
{
    private const double LogSeconds = 2d;

    /// <summary>The server parts: they act only when this game is a server (dedicated or hosted).</summary>
    internal static void InitializeServerParts()
    {
        ReportScheduler.Initialize();
        ServerRelay.Initialize();
        BossAnnouncer.Initialize();

        if (RuleLog.IsOn())
        {
            ModLog.Every("PluginSupport.InitializeServerParts", LogSeconds,
                $"PluginSupport.InitializeServerParts: batchMode={Application.isBatchMode}");
        }
    }

    /// <summary>
    ///     Applies the required patches, creates the report window and applies the optional ones. The optional patches
    ///     are applied one at a time: they only matter while the window is open, so none of them may stop the plugin
    ///     loading.
    /// </summary>
    internal static void ApplyPatches(Harmony harmony, GameObject host)
    {
        VersionEnforcement.Initialize();
        PatchInstaller.ApplyRequired(harmony);

        // The in-game weekly report window (UI Toolkit, created from code by a component on the plugin's GameObject).
        ReportWindow.Create(host);
        PatchInstaller.ApplyOptional(harmony);

        if (RuleLog.IsOn())
        {
            ModLog.Every("PluginSupport.ApplyPatches", LogSeconds, $"PluginSupport.ApplyPatches: host={host}");
        }
    }

    /// <summary>The "loaded" line, the rule-log hookup and the notes about webhooks and the config lock.</summary>
    internal static void LogLoaded()
    {
        ModLog.Info(ValheimDiscordRelayPlugin.ModName + " " + ValheimDiscordRelayPlugin.ModVersion + " loaded (" +
                    DescribeBuild() + "). EnableMod=" + ModSettings.EnableMod.Value);
        RuleLog.Sink = ModLog.Verbose; // the pure code logs through ModLog (PROJECT_RULES 8, KydlCore D-103)
        RuleLog.DebugOn = () => ModSettings.DebugLog != null && ModSettings.DebugLog.Value;
        WarnAboutSharedWebhooks();
        ModLog.Info("ServerSync active (webhook URLs only the server uses are never synced to players). Config lock: " +
                    (AdminConfig.LockConfiguration.Value
                        ? "ON - admins only."
                        : "OFF - any player can change synced settings."));
    }

    /// <summary>One frame of work, on the server side and in the player's game.</summary>
    internal static void Tick()
    {
        // Works with the mod switched off too: an admin must be able to switch it back on from the game.
        AdminSettingsChannel.Tick();
        bool on = ModSettings.On;

        if (on)
        {
            // server side: both do nothing unless this game is the server, and throttle themselves
            PlayerNotifications.Tick();
            ReportScheduler.Tick();

            TickCapture();
            TickSafely("Boss damage report update failed. ", BossKillTracker.Tick);
            TickSafely("[Report] Weekly report update failed. ", ReportTracker.Tick);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("PluginSupport.Tick", LogSeconds, $"PluginSupport.Tick: modOn={on}");
        }
    }

    /// <summary>The player's game; a dedicated server has no screen to capture.</summary>
    private static void TickCapture()
    {
        bool dedicated = ZNet.instance != null && ZNet.instance.IsDedicated();

        try
        {
            if (!dedicated)
            {
                ValheimDiscordRelayPlugin.CaptureService.Tick();
            }
        }
        catch (Exception ex)
        {
            ModLog.Error("Capture update failed. " + ex);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("PluginSupport.TickCapture", LogSeconds, $"PluginSupport.TickCapture: dedicated={dedicated}");
        }
    }

    private static void TickSafely(string failure, Action tick)
    {
        bool failed = false;
        try
        {
            tick();
        }
        catch (Exception ex)
        {
            failed = true;
            ModLog.Error(failure + ex);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("PluginSupport.TickSafely", LogSeconds,
                $"PluginSupport.TickSafely: {tick.Method.DeclaringType?.Name} ran, failed={failed}");
        }
    }

    /// <summary>"build &lt;tag&gt;, dll written &lt;UTC time&gt;" for the startup log lines.</summary>
    internal static string DescribeBuild()
    {
        string written;

        try
        {
            string location = typeof(ValheimDiscordRelayPlugin).Assembly.Location;
            written = !string.IsNullOrEmpty(location) && File.Exists(location)
                ? File.GetLastWriteTimeUtc(location).ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture)
                : "unknown";
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"Plugin.56: caught {caught.GetType().FullName}: {caught.Message}");
            }

            written = "unknown";
        }

        string describeBuild = "build " + ValheimDiscordRelayPlugin.BuildTag + ", dll written " + written;

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ValheimDiscordRelayPlugin.DescribeBuild: returns {describeBuild}");
        }

        return describeBuild;
    }

    /// <summary>
    ///     The webhooks the players' games upload to (screenshots, death videos, boss videos, clips) are sent to every
    ///     player, because each game posts its own video straight to Discord. Say so once in the log, so the admin
    ///     knows those webhooks are not secret and should not be one that can reach anything important.
    /// </summary>
    private static void WarnAboutSharedWebhooks()
    {
        int sharedCount = 0;

        try
        {
            var shared = new List<string>();
            AddIfSet(shared, ClientConfig.ScreenshotWebhookUrl, "Screenshots");
            AddIfSet(shared, ClientConfig.DeathVideoWebhookUrl, "Player Deaths");
            AddIfSet(shared, BossConfig.WebhookUrl, "Boss Death");
            AddIfSet(shared, ClipConfig.WebhookUrl, "Clips");

            sharedCount = shared.Count;

            if (shared.Count > 0)
            {
                ModLog.Info("Webhook URL(s) sent to every player's game (not secret, use dedicated channels): " +
                            string.Join(", ", shared.ToArray()) + ".");
            }
        }
        catch (Exception ex)
        {
            ModLog.Warn("Could not check the shared webhooks: " + ex.Message);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("PluginSupport.WarnAboutSharedWebhooks", LogSeconds,
                $"PluginSupport.WarnAboutSharedWebhooks: shared={sharedCount}");
        }
    }

    private static void AddIfSet(List<string> names, ConfigEntry<string> entry, string section)
    {
        if (entry != null && !string.IsNullOrWhiteSpace(entry.Value))
        {
            names.Add("[" + section + "]");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ValheimDiscordRelayPlugin.AddIfSet(names={names}, entry={entry}, section={section})");
        }
    }
}
