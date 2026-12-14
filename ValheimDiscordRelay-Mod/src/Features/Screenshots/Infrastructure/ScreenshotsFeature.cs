// ScreenshotsFeature.cs - Screenshots sent to Discord by hotkey or the hub buttons. Gate: EnableMod and ...

using KydlCore.Common;
using KydlCore.Core;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.Screenshots.Infrastructure;

/// <summary>
///     Screenshots sent to Discord by hotkey or the hub buttons. Gate: EnableMod and [Screenshots] Enable. The code
///     that does the work reads the gate itself; this class carries the switch state for the FeatureRegistry.
/// </summary>
internal sealed class ScreenshotsFeature : IFeature
{
    internal const string FeatureId = "screenshots";

    /// <summary>True between Start and Stop.</summary>
    internal static bool Running { get; private set; }

    public string Id => FeatureId;

    public bool IsEnabled()
    {
        bool isEnabled = Functions.IsOn(ModSettings.On,
            ClientConfig.ScreenshotServerEnabled != null && ClientConfig.ScreenshotServerEnabled.Value);
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ScreenshotsFeature.IsEnabled: returns {isEnabled}");
        }

        return isEnabled;
    }

    public bool Start()
    {
        Running = true;
        ModLog.Verbose($"ScreenshotsFeature.Start: started, running={Running}");
        return Running;
    }

    public bool Stop()
    {
        Running = false;
        ModLog.Verbose($"ScreenshotsFeature.Stop: stopped, running={Running}");
        return !Running;
    }
}
