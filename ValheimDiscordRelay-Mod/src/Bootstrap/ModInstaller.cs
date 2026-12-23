// ModInstaller.cs - The start and the end of the mod: its page in the F6 menu and its features.

using System.Collections.Generic;
using BepInEx.Configuration;
using KydlCore.Common;
using KydlCore.Core;
using KydlCore.Features.Hub.Contracts;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Features.Chat.Infrastructure;
using ValheimDiscordRelay.Features.Clips.Infrastructure;
using ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;
using ValheimDiscordRelay.Features.PlayerNotifications.Infrastructure;
using ValheimDiscordRelay.Features.Screenshots.Infrastructure;
using ValheimDiscordRelay.Features.ServerNotifications.Infrastructure;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;
using ValheimDiscordRelay.Presentation.Hub.Registration;
using ClientCaptureService = ValheimDiscordRelay.Shared.Capture.ClientCaptureService;

namespace ValheimDiscordRelay.Bootstrap;

/// <summary>
///     Starts and stops the mod: its page in the F6 menu (with the screenshot buttons on top of the Screenshots tab;
///     none on a dedicated server) and its features (through KydlCore's KyModInstaller).
/// </summary>
internal sealed class ModInstaller : KyModInstaller
{
    private readonly ClientCaptureService _capture;
    private readonly bool _showHub;

    internal ModInstaller(ConfigFile config, ClientCaptureService capture, bool showHub)
        : base(ValheimDiscordRelayPlugin.ModGuid, ValheimDiscordRelayPlugin.ModName, config)
    {
        _capture = capture;
        _showHub = showHub;
        ModLog.Verbose($"ModInstaller: made for {Title}, F6 page={showHub}");
    }

    internal static ModInstaller Current => Find<ModInstaller>();

    /// <inheritdoc />
    protected override bool RegisterPage()
    {
        bool page = !_showHub || HubTabs.RegisterModPage(Config, _capture);
        ModLog.Verbose($"ModInstaller.RegisterPage: returns {page}");
        return page;
    }

    /// <inheritdoc />
    protected override bool UnregisterPage()
    {
        bool gone = !_showHub || HubTabs.UnregisterModPage();
        ModLog.Verbose($"ModInstaller.UnregisterPage: returns {gone}");
        return gone;
    }

    /// <inheritdoc />
    protected override IEnumerable<IFeature> CreateFeatures()
    {
        IFeature[] features =
        {
            new ChatFeature(), new ScreenshotsFeature(), new ClipsFeature(), new PlayerDeathsFeature(),
            new BossDeathFeature(), new ServerNotificationsFeature(), new PlayerNotificationsFeature(),
            new WeeklyReportFeature()
        };
        ModLog.Verbose($"ModInstaller.CreateFeatures: returns {features.Length} feature(s)");
        return features;
    }
}
