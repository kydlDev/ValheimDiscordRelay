using KydlCore.Common;
using KydlCore.Core;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

/// <summary>
///     Player death messages, death camera and death videos. Gate: EnableMod and [Player Deaths] Enable. The code that
///     does the work reads the gate itself; this class carries the switch state for the FeatureRegistry.
/// </summary>
internal sealed class PlayerDeathsFeature : IFeature
{
    internal const string FeatureId = "playerdeaths";

    /// <summary>True between Start and Stop.</summary>
    internal static bool Running { get; private set; }

    public string Id => FeatureId;

    public bool IsEnabled()
    {
        if (RuleLog.IsOn()) ModLog.Verbose($"PlayerDeathsFeature.IsEnabled()");
        return Functions.IsOn(ModSettings.On,
            ClientConfig.DeathServerEnabled != null && ClientConfig.DeathServerEnabled.Value);
    }

    public bool Start()
    {
        Running = true;
        ModLog.Verbose($"PlayerDeathsFeature.Start: started, running={Running}");
        return Running;
    }

    public bool Stop()
    {
        Running = false;
        ModLog.Verbose($"PlayerDeathsFeature.Stop: stopped, running={Running}");
        return !Running;
    }
}
