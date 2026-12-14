// ServerNotificationsFeature.cs - Server up / down / restart notifications. Gate: EnableMod and [Server Notifications]
// ...

using KydlCore.Common;
using KydlCore.Core;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.ServerNotifications.Infrastructure;

/// <summary>
///     Server up / down / restart notifications. Gate: EnableMod and [Server Notifications] Enable. The code that does
///     the work reads the gate itself; this class carries the switch state for the FeatureRegistry.
/// </summary>
internal sealed class ServerNotificationsFeature : IFeature
{
    internal const string FeatureId = "servernotifications";

    /// <summary>True between Start and Stop.</summary>
    internal static bool Running { get; private set; }

    public string Id => FeatureId;

    public bool IsEnabled()
    {
        bool isEnabled = Functions.IsOn(ModSettings.On,
            ServerConfig.ServerNotificationsEnabled != null && ServerConfig.ServerNotificationsEnabled.Value);
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ServerNotificationsFeature.IsEnabled: returns {isEnabled}");
        }

        return isEnabled;
    }

    public bool Start()
    {
        Running = true;
        ModLog.Verbose($"ServerNotificationsFeature.Start: started, running={Running}");
        return Running;
    }

    public bool Stop()
    {
        Running = false;
        ModLog.Verbose($"ServerNotificationsFeature.Stop: stopped, running={Running}");
        return !Running;
    }
}
