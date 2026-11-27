using System;
using HarmonyLib;
using ValheimDiscordRelay.Core;
using KydlCore.Common;

namespace ValheimDiscordRelay.Client;

/// <summary>
/// Registers the boss video RPCs once the game (and with it the routed-RPC object of this connection) exists.
/// </summary>
[HarmonyPatch(typeof(Game), "Start")]
internal static class BossVideoRpcRegistrationPatch
{
    private static void Postfix()
    {
        if (RuleLog.IsOn()) ModLog.Every("BossVideoRpcRegistrationPatch.Postfix", 2d, $"BossVideoRpcRegistrationPatch.Postfix: ZRoutedRpc present={(ZRoutedRpc.instance != null)}");
        try
        {
            BossVideoRpc.Register();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn()) RuleLog.Verbose($"BossVideoRpcRegistrationPatch.21: caught {ex.GetType().FullName}: {ex.Message}");
            RelayDiagnostics.Error("Could not register the boss video RPCs.", ex);
        }
    }
}
