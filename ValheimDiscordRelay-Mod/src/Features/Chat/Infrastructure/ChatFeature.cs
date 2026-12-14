// ChatFeature.cs - The chat relay (game chat to the Discord chat webhooks). Gate: EnableMod and [Chat] ...

using KydlCore.Common;
using KydlCore.Core;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.Chat.Infrastructure;

/// <summary>
///     The chat relay (game chat to the Discord chat webhooks). Gate: EnableMod and [Chat] Enable. The code that does
///     the work reads the gate itself; this class carries the switch state for the FeatureRegistry.
/// </summary>
internal sealed class ChatFeature : IFeature
{
    internal const string FeatureId = "chat";

    /// <summary>True between Start and Stop.</summary>
    internal static bool Running { get; private set; }

    public string Id => FeatureId;

    public bool IsEnabled()
    {
        {
            bool isEnabled = Functions.IsOn(ModSettings.On, ServerConfig.Enabled != null && ServerConfig.Enabled.Value);
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ChatFeature.IsEnabled: returns {isEnabled} (line 24)");
            }

            return isEnabled;
        }
    }

    public bool Start()
    {
        Running = true;
        ModLog.Verbose($"ChatFeature.Start: started, running={Running}");
        return Running;
    }

    public bool Stop()
    {
        Running = false;
        ModLog.Verbose($"ChatFeature.Stop: stopped, running={Running}");
        return !Running;
    }
}
