using BepInEx.Configuration;
using KydlCore.Common;
using ValheimDiscordRelay.Client;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Hub.Registration;

/// <summary>What Valheim Discord Relay declares to the KY hub (F6): its title and the settings tab (every config entry, one tab per category); the Screenshots tab also has the "Take a screenshot now" panel on top.</summary>
internal static class HubTabs
{
    internal const string SettingsId = "settings";

    /// <summary>Registers the mod page (a game client only; a dedicated server has no hub window).</summary>
    internal static bool RegisterModPage(ConfigFile config, ClientCaptureService service)
    {
        global::KydlCore.Features.Hub.Contracts.KyHub.SetModTitle(ValheimDiscordRelayPlugin.ModGuid, "Valheim Discord Relay");
        ScreenshotHubPage.Register(ValheimDiscordRelayPlugin.ModGuid, config, service);
        bool registered = global::KydlCore.Features.Hub.Contracts.KyHub.HasTab(ValheimDiscordRelayPlugin.ModGuid, SettingsId);
        ModLog.Verbose("HubTabs: settings tab " + (registered ? "registered" : "FAILED"));
        return registered;
    }

    internal static bool UnregisterModPage()
    {
        global::KydlCore.Features.Hub.Contracts.KyHub.RemoveGroupPanel(ValheimDiscordRelayPlugin.ModGuid, ScreenshotHubPage.ScreenshotsGroup);
        global::KydlCore.Features.Hub.Contracts.KyHub.RemoveTab(ValheimDiscordRelayPlugin.ModGuid, SettingsId);
        { var returnedAt28 = !global::KydlCore.Features.Hub.Contracts.KyHub.HasTab(ValheimDiscordRelayPlugin.ModGuid, SettingsId); if (RuleLog.IsOn()) ModLog.Verbose($"HubTabs.UnregisterModPage: returns {returnedAt28} (line 28)"); return returnedAt28; }
    }
}
