// HubTabs.cs - What Valheim Discord Relay declares to the KY hub (F6): its title and the settings tab ...

using BepInEx.Configuration;
using KydlCore.Common;
using KydlCore.Features.Hub.Contracts;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared.Capture;

namespace ValheimDiscordRelay.Presentation.Hub.Registration;

/// <summary>
///     What Valheim Discord Relay declares to the KY hub (F6): its title and the settings tab (every config entry, one
///     tab per category); the Screenshots tab also has the "Take a screenshot now" panel on top.
/// </summary>
internal static class HubTabs
{
    internal const string SettingsId = "settings";

    /// <summary>Registers the mod page (a game client only; a dedicated server has no hub window).</summary>
    internal static bool RegisterModPage(ConfigFile config, ClientCaptureService service)
    {
        KyHub.SetModTitle(ValheimDiscordRelayPlugin.ModGuid, Loc.T("vdr_mod_title"));
        ScreenshotHubPage.Register(ValheimDiscordRelayPlugin.ModGuid, config, service);
        bool registered = KyHub.HasTab(ValheimDiscordRelayPlugin.ModGuid, SettingsId);
        ModLog.Verbose("HubTabs: settings tab " + (registered ? "registered" : "FAILED"));
        return registered;
    }

    internal static bool UnregisterModPage()
    {
        KyHub.RemoveGroupPanel(ValheimDiscordRelayPlugin.ModGuid, ScreenshotHubPage.ScreenshotsGroup);
        KyHub.RemoveTab(ValheimDiscordRelayPlugin.ModGuid, SettingsId);
        {
            bool unregisterModPage = !KyHub.HasTab(ValheimDiscordRelayPlugin.ModGuid, SettingsId);
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"HubTabs.UnregisterModPage: returns {unregisterModPage} (line 28)");
            }

            return unregisterModPage;
        }
    }
}
