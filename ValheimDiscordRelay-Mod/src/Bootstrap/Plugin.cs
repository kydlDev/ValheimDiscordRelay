// Plugin.cs - The ONE plugin of the mod: wires up the config, the server relay, the capture service ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using KydlCore.Bootstrap;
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
using ClientCaptureService = ValheimDiscordRelay.Shared.Capture.ClientCaptureService;

namespace ValheimDiscordRelay.Bootstrap;

/// <summary>
///     The ONE plugin of the mod: wires up the config, the server relay, the capture service in the player's game and
///     the Harmony patches. What runs is decided at run time, not by two plugin classes: the server parts act only when
///     this game is a server (dedicated or hosted), the capture parts only in a game with a screen. A hosted world runs
///     both.
/// </summary>
[BepInPlugin(ModGuid, ModName, ModVersion)]
[BepInDependency(Plugin.ModGuid, "1.2.4")]
// Network check: this mod's own ServerSync (Integrations/Harmony/ServerSync, Shared/Server/VersionEnforcement, [Admin]
// Server - Require Same Version). KydlCore's KyNetwork is NOT used here: it would add a second version check that
// ignores that setting. MIGRATION_PLAN part 0 (decision Agent-36 2026-11-27, ValheimDiscordRelay D-entry).
[SuppressMessage("Major Code Smell", "S2931:Classes with \"IDisposable\" members should implement \"IDisposable\"",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S2696:Instance members should not write to \"static\" fields",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S2339:Public constant members should not be used",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S2223:Non-constant static fields should not be visible",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S1200:Classes should not be coupled to too many other classes",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
public sealed class ValheimDiscordRelayPlugin : BaseUnityPlugin
{
    private const double Number2 = 2d;

    public const string
        ModGuid = "com.kydldev.ValheimDiscordRelay"; // also the config file name: com.kydldev.ValheimDiscordRelay.cfg

    public const string ModName = "ValheimDiscordRelay";
    public const string ModVersion = "2.1.3";

    /// <summary>
    ///     Names what is special about this build, so a log can be matched to the code that produced it even when the
    ///     version number has not changed between two test builds.
    /// </summary>
    public const string BuildTag = "kydlcore-1";

    internal static ClientCaptureService CaptureService;
    internal static bool SuppressChatRelay;

    private Harmony _harmony;
    private ModInstaller _installer;
    private bool _refreshQueued;

    private void Awake()
    {
        ModLog.Init(Logger, ModName, () => ModSettings.Verbose);
        ModSettings.Bind(Config);
        Loc.Register(VdrText
            .En); // translation table: config/ValheimDiscordRelay/translation/English.json (KydlCore 1.2.4)

        ReportScheduler.Initialize();
        ServerRelay.Initialize();
        BossAnnouncer.Initialize();

        CaptureService = new ClientCaptureService(this);
        CaptureService.Initialize();

        // The F6 hub page (one settings tab per config category; the Screenshots tab has the screenshot buttons on top)
        // and the features; a dedicated server has no hub window.
        _installer = new ModInstaller(Config, CaptureService, !Application.isBatchMode);
        if (!_installer.Install())
        {
            ModLog.Warn($"ModInstaller did not finish; see the lines above (batch mode {Application.isBatchMode}).");
        }

        Config.SettingChanged += (s, e) => _refreshQueued = true;

        _harmony = new Harmony(ModGuid);

        VersionEnforcement.Initialize();
        PatchInstaller.ApplyRequired(_harmony);

        // The in-game weekly report window (UI Toolkit, created from code by a component on this plugin's GameObject).
        // Its patches are applied one at a time: they only matter while the window is open, so none of them may stop
        // the plugin loading.
        ReportWindow.Create(gameObject);
        PatchInstaller.ApplyOptional(_harmony);

        // Fires for the menu's Quit button, Alt+F4 and the window's close button alike.
        Application.quitting += HandleApplicationQuit;

        ModLog.Info(ModName + " " + ModVersion + " loaded (" + DescribeBuild() + "). EnableMod=" +
                    ModSettings.EnableMod.Value);
        RuleLog.Sink = ModLog.Verbose; // the pure code logs through ModLog (PROJECT_RULES 8, KydlCore D-103)
        RuleLog.DebugOn = () => ModSettings.DebugLog != null && ModSettings.DebugLog.Value;
        WarnAboutSharedWebhooks();
        ModLog.Info("ServerSync active (webhook URLs only the server uses are never synced to players). Config lock: " +
                    (AdminConfig.LockConfiguration.Value
                        ? "ON - admins only."
                        : "OFF - any player can change synced settings."));
    }

    private void Update()
    {
        if (_refreshQueued)
        {
            _refreshQueued = false;
            if (_installer != null)
            {
                _installer.Refresh();
            }
        }

        AdminSettingsChannel
            .Tick(); // works with the mod switched off too: an admin must be able to switch it back on from the game
        if (!ModSettings.On)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ValheimDiscordRelayPlugin.Update:146", Number2,
                    $"ValheimDiscordRelayPlugin.Update: returns (line 146) - when !ModSettings.On: " +
                    $"ModSettings.On={ModSettings.On}");
            }

            return;
        }

        // server side: both do nothing unless this game is the server, and throttle themselves
        PlayerNotifications.Tick();
        ReportScheduler.Tick();

        // player's game
        try
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ValheimDiscordRelayPlugin.Update:156", Number2,
                        $"ValheimDiscordRelayPlugin.Update: returns (line 156) - when ZNet.instance != null && " +
                        $"ZNet.instance.IsDedicated(): ZNet.instance={ZNet.instance}");
                }

                return;
            }

            CaptureService.Tick();
        }
        catch (Exception ex)
        {
            ModLog.Error("Capture update failed. " + ex);
        }

        try
        {
            BossKillTracker.Tick();
        }
        catch (Exception ex)
        {
            ModLog.Error("Boss damage report update failed. " + ex);
        }

        try
        {
            ReportTracker.Tick();
        }
        catch (Exception ex)
        {
            ModLog.Error("[Report] Weekly report update failed. " + ex);
        }
    }

    private void OnDestroy()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ValheimDiscordRelayPlugin.OnDestroy: _installer={_installer}, _harmony={_harmony}");
        }

        Application.quitting -= HandleApplicationQuit;

        if (_installer != null)
        {
            _installer.Uninstall();
        }

        ReportScheduler.Shutdown();
        ServerRelay.Shutdown();

        if (CaptureService != null)
        {
            CaptureService.Dispose();
        }

        if (_harmony != null)
        {
            _harmony.UnpatchSelf();
        }
    }

    /// <summary>
    ///     Unity message, sent to every MonoBehaviour when the application quits. Together with Application.quitting
    ///     (the handler ignores the second call) so the quit is caught whichever fires first.
    /// </summary>
    private void OnApplicationQuit()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ValheimDiscordRelayPlugin.OnApplicationQuit: capture service present={CaptureService != null}");
        }

        HandleApplicationQuit();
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

        {
            string describeBuild = "build " + BuildTag + ", dll written " + written;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ValheimDiscordRelayPlugin.DescribeBuild: returns {describeBuild} (line 61)");
            }

            return describeBuild;
        }
    }

    /// <summary>
    ///     The webhooks the players' games upload to (screenshots, death videos, boss videos, clips) are sent to every
    ///     player, because each game posts its own video straight to Discord. Say so once in the log, so the admin
    ///     knows those webhooks are not secret and should not be one that can reach anything important.
    /// </summary>
    private static void WarnAboutSharedWebhooks()
    {
        try
        {
            var shared = new List<string>();
            AddIfSet(shared, ClientConfig.ScreenshotWebhookUrl, "Screenshots");
            AddIfSet(shared, ClientConfig.DeathVideoWebhookUrl, "Player Deaths");
            AddIfSet(shared, BossConfig.WebhookUrl, "Boss Death");
            AddIfSet(shared, ClipConfig.WebhookUrl, "Clips");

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
    }

    private static void AddIfSet(List<string> names, ConfigEntry<string> entry, string section)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ValheimDiscordRelayPlugin.AddIfSet(names={names}, entry={entry}, section={section})");
        }

        if (entry != null && !string.IsNullOrWhiteSpace(entry.Value))
        {
            names.Add("[" + section + "]");
        }
    }

    /// <summary>Posts a death message to in-game chat without it being relayed a second time to Discord.</summary>
    /// <param name="message">The death message to post.</param>
    internal static void SendDeathShout(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ValheimDiscordRelayPlugin.SendDeathShout:189", Number2,
                    $"ValheimDiscordRelayPlugin.SendDeathShout: returns (line 189) - inputs (message={message})");
            }

            return;
        }

        try
        {
            if (Chat.instance == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ValheimDiscordRelayPlugin.SendDeathShout:194", Number2,
                        $"ValheimDiscordRelayPlugin.SendDeathShout: returns (line 194) - inputs (message={message})");
                }

                return;
            }

            SuppressChatRelay = true;
            Chat.instance.SendText(Talker.Type.Shout, message);
        }
        catch (Exception ex)
        {
            ModLog.Error("Could not send death message to game chat. " + ex);
        }
        finally
        {
            SuppressChatRelay = false;
        }
    }

    /// <summary>
    ///     The game is quitting: stop any death/boss video that is still being processed and send what it was holding.
    /// </summary>
    private static void HandleApplicationQuit()
    {
        try
        {
            if (CaptureService != null)
            {
                CaptureService.OnApplicationQuitting();
            }
        }
        catch (Exception ex)
        {
            ModLog.Error("Could not process the game quit. " + ex);
        }
    }
}
