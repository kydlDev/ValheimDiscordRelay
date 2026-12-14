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
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class BossVideoRpcRegistrationPatch
{
    private const double Number2 = 2d;

    private static void Postfix()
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
