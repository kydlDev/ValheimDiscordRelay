// BossDeathFeature.cs - Boss kill announcements and boss death videos. Gate: EnableMod and [Boss Death] ...

using KydlCore.Common;
using KydlCore.Core;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.BossDeath.Infrastructure;

/// <summary>
///     Boss kill announcements and boss death videos. Gate: EnableMod and [Boss Death] Enable. The code that does the
///     work reads the gate itself; this class carries the switch state for the FeatureRegistry.
/// </summary>
internal sealed class BossDeathFeature : IFeature
{
    internal const string FeatureId = "bossdeath";

    /// <summary>True between Start and Stop.</summary>
    internal static bool Running { get; private set; }

    public string Id => FeatureId;

    public bool IsEnabled()
    {
        {
            bool isEnabled = Functions.IsOn(ModSettings.On, BossConfig.Enabled != null && BossConfig.Enabled.Value);
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"BossDeathFeature.IsEnabled: returns {isEnabled} (line 24)");
            }

            return isEnabled;
        }
    }

    public bool Start()
    {
        Running = true;
        ModLog.Verbose($"BossDeathFeature.Start: started, running={Running}");
        return Running;
    }

    public bool Stop()
    {
        Running = false;
        ModLog.Verbose($"BossDeathFeature.Stop: stopped, running={Running}");
        return !Running;
    }
}
