// ClipsFeature.cs - Hotkey video clips. Gate: EnableMod and [Clips] Enable. The code that does the work ...

using KydlCore.Common;
using KydlCore.Core;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.Clips.Infrastructure;

/// <summary>
///     Hotkey video clips. Gate: EnableMod and [Clips] Enable. The code that does the work reads the gate itself; this
///     class carries the switch state for the FeatureRegistry.
/// </summary>
internal sealed class ClipsFeature : IFeature
{
    internal const string FeatureId = "clips";

    /// <summary>True between Start and Stop.</summary>
    internal static bool Running { get; private set; }

    public string Id => FeatureId;

    public bool IsEnabled()
    {
        {
            bool isEnabled = Functions.IsOn(ModSettings.On,
                ClipConfig.ServerEnabled != null && ClipConfig.ServerEnabled.Value);
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ClipsFeature.IsEnabled: returns {isEnabled} (line 24)");
            }

            return isEnabled;
        }
    }

    public bool Start()
    {
        Running = true;
        ModLog.Verbose($"ClipsFeature.Start: started, running={Running}");
        return Running;
    }

    public bool Stop()
    {
        Running = false;
        ModLog.Verbose($"ClipsFeature.Stop: stopped, running={Running}");
        return !Running;
    }
}
