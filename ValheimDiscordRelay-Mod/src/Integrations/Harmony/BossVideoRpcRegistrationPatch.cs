// BossVideoRpcRegistrationPatch.cs - Registers the boss video RPCs once the game (and with it the routed-RPC object of
// this ...

using System;
using System.Diagnostics.CodeAnalysis;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Integrations.Harmony;

/// <summary>
///     Registers the boss video RPCs once the game (and with it the routed-RPC object of this connection) exists.
/// </summary>
[HarmonyPatch(typeof(Game), "Start")]
internal static class BossVideoRpcRegistrationPatch
{
    private const double Number2 = 2d;

    internal static void Postfix()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossVideoRpcRegistrationPatch.Postfix", Number2,
                $"BossVideoRpcRegistrationPatch.Postfix: ZRoutedRpc present={ZRoutedRpc.instance != null}");
        }

        try
        {
            BossVideoRpc.Register();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossVideoRpcRegistrationPatch.21: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not register the boss video RPCs.", ex);
        }
    }
}
