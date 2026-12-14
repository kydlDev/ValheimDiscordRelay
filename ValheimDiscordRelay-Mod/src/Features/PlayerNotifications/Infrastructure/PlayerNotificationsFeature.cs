// PlayerNotificationsFeature.cs - Player arrival and leave notifications. Gate: EnableMod and [Player Notifications]
// ...

using KydlCore.Common;
using KydlCore.Core;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.PlayerNotifications.Infrastructure;

/// <summary>
///     Player arrival and leave notifications. Gate: EnableMod and [Player Notifications] Enable. The code that does
///     the work reads the gate itself; this class carries the switch state for the FeatureRegistry.
/// </summary>
internal sealed class PlayerNotificationsFeature : IFeature
{
    internal const string FeatureId = "playernotifications";

    /// <summary>True between Start and Stop.</summary>
    internal static bool Running { get; private set; }

    public string Id => FeatureId;

    public bool IsEnabled()
    {
        bool isEnabled = Functions.IsOn(ModSettings.On,
            PlayerNotificationConfig.Enabled != null && PlayerNotificationConfig.Enabled.Value);
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"PlayerNotificationsFeature.IsEnabled: returns {isEnabled}");
        }

        return isEnabled;
    }

    public bool Start()
    {
        Running = true;
        ModLog.Verbose($"PlayerNotificationsFeature.Start: started, running={Running}");
        return Running;
    }

    public bool Stop()
    {
        Running = false;
        ModLog.Verbose($"PlayerNotificationsFeature.Stop: stopped, running={Running}");
        return !Running;
    }
}
