using BepInEx.Configuration;
using KydlCore.Common;
using KydlCore.Core;
using ValheimDiscordRelay.Client;
using ValheimDiscordRelay.Presentation.Hub.Registration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Bootstrap;

/// <summary>Composition root: the mod's KY hub page (title, one settings tab per config category, the screenshot panel on top of the Screenshots tab) and its features in the FeatureRegistry (MIGRATION_DECISIONS A4).</summary>
internal sealed class ModInstaller
{
    private readonly ConfigFile _config;
    private readonly ClientCaptureService _capture;
    private readonly bool _showHub;

    internal ModInstaller(ConfigFile config, ClientCaptureService capture, bool showHub)
    {
        _config = config;
        _capture = capture;
        _showHub = showHub;
        Features = new FeatureRegistry(line => ModLog.Verbose(line));
    }

    internal static ModInstaller Current { get; private set; }

    internal FeatureRegistry Features { get; }

    internal bool Install()
    {
        Current = this;
        bool page = !_showHub || HubTabs.RegisterModPage(_config, _capture);
        bool added = true;
        IFeature[] features =
        {
            new ChatFeature(),
            new ScreenshotsFeature(),
            new ClipsFeature(),
            new PlayerDeathsFeature(),
            new BossDeathFeature(),
            new ServerNotificationsFeature(),
            new PlayerNotificationsFeature(),
            new WeeklyReportFeature()
        };

        foreach (IFeature feature in features)
        {
            OperationResponse<int> add = Features.Add(feature);
            if (!add.IsSuccess)
            {
                added = false;
                ModLog.Error("ModInstaller: " + add.Reason);
            }
        }

        { var returnedAt56 = page && added && Refresh(); if (RuleLog.IsOn()) ModLog.Verbose($"ModInstaller.Install: returns {returnedAt56} (line 56)"); return returnedAt56; }
    }

    internal bool Refresh()
    {
        OperationResponse<int> r = Features.Refresh();
        if (r.Status == ResponseStatus.Failed)
        {
            ModLog.Warn("ModInstaller: " + r.Reason);
        }
        else
        {
            ModLog.Verbose("ModInstaller: refresh - " + r);
        }

        { var returnedAt71 = r.IsSuccess; if (RuleLog.IsOn()) ModLog.Every("ModInstaller.Refresh:71", 2d, $"ModInstaller.Refresh: returns {returnedAt71} (line 71)"); return returnedAt71; }
    }

    internal bool Uninstall()
    {
        OperationResponse<int> r = Features.StopAll();
        bool gone = !_showHub || HubTabs.UnregisterModPage();
        if (Current == this)
        {
            Current = null;
        }

        { var returnedAt84 = r.IsSuccess && gone; if (RuleLog.IsOn()) ModLog.Verbose($"ModInstaller.Uninstall: returns {returnedAt84} (line 84)"); return returnedAt84; }
    }
}
