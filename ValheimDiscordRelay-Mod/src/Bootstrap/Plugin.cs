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
[BepInDependency("com.kydldev.KydlCore", "1.3.0")]
// Network check: KydlCore's ServerSync, registered in Configuration/SyncedConfig.cs; the exact-version rule is switched
// by Shared/Server/VersionEnforcement ([Admin] Server - Require Same Version).
public sealed class ValheimDiscordRelayPlugin : BaseUnityPlugin, IDisposable
{
    private const double Number2 = 2d;

    // The BepInPlugin attribute needs constants, so these stay constants; internal, because nothing outside this mod
    // reads them.
    internal const string
        ModGuid = "com.kydldev.ValheimDiscordRelay"; // also the config file name: com.kydldev.ValheimDiscordRelay.cfg

    internal const string ModName = "ValheimDiscordRelay";
    internal const string ModVersion = "2.1.3";

    /// <summary>
    ///     Names what is special about this build, so a log can be matched to the code that produced it even when the
    ///     version number has not changed between two test builds.
    /// </summary>
    internal const string BuildTag = "kydlcore-1";

    internal static ClientCaptureService CaptureService { get; set; }
    internal static bool SuppressChatRelay { get; set; }

    private Harmony _harmony;
    private ModInstaller _installer;
    private bool _refreshQueued;

    private void Awake()
    {
        ModLog.Init(Logger, ModName, () => ModSettings.Verbose);
        ModSettings.Bind(Config);
        KyConfigText.Register(Config);

        // translation table: config/ValheimDiscordRelay/translation/English.json (KydlCore 1.3.0)
        Loc.Register(VdrText.En);

        PluginSupport.InitializeServerParts();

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
        PluginSupport.ApplyPatches(_harmony, gameObject);

        // Fires for the menu's Quit button, Alt+F4 and the window's close button alike.
        Application.quitting += HandleApplicationQuit;

        PluginSupport.LogLoaded();
    }

    private void Update()
    {
        bool refresh = _refreshQueued;

        if (refresh)
        {
            _refreshQueued = false;
            if (_installer != null)
            {
                _installer.Refresh();
            }
        }

        PluginSupport.Tick();

        if (RuleLog.IsOn())
        {
            ModLog.Every("ValheimDiscordRelayPlugin.Update", Number2,
                $"ValheimDiscordRelayPlugin.Update: refreshed={refresh}");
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

        Dispose();
    }

    /// <summary>Takes this mod's Harmony patches off again (what disposing a Harmony instance does).</summary>
    public void Dispose()
    {
        IDisposable harmony = _harmony;

        if (harmony != null)
        {
            harmony.Dispose();
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ValheimDiscordRelayPlugin.Dispose: harmony={harmony}");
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
        string describeBuild = PluginSupport.DescribeBuild();

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ValheimDiscordRelayPlugin.DescribeBuild: returns {describeBuild} (line 61)");
        }

        return describeBuild;
    }

    /// <summary>Posts a death message to in-game chat without it being relayed a second time to Discord.</summary>
    /// <param name="message">The death message to post.</param>
    internal static void SendDeathShout(string message)
    {
        bool usable = !string.IsNullOrWhiteSpace(message);

        try
        {
            if (usable && Chat.instance != null)
            {
                SuppressChatRelay = true;
                Chat.instance.SendText(Talker.Type.Shout, message);
            }
        }
        catch (Exception ex)
        {
            ModLog.Error("Could not send death message to game chat. " + ex);
        }
        finally
        {
            SuppressChatRelay = false;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ValheimDiscordRelayPlugin.SendDeathShout", Number2,
                $"ValheimDiscordRelayPlugin.SendDeathShout: usable={usable}, message={message}");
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
