// BossKillPatches.cs - Measures how much of the boss's health each hit removes (the real amount after ...

using System;
using System.Diagnostics.CodeAnalysis;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Integrations.Harmony;

/// <summary>
///     Measures how much of the boss's health each hit removes (the real amount after resistances).
///     Character.RPC_Damage only runs on the boss's owner.
/// </summary>
[HarmonyPatch(typeof(Character), "RPC_Damage")]
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class BossDamagePatch
{
    private const double Number22 = 2d;

    private static void Prefix(Character __instance, HitData hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossDamagePatch.Prefix", Number22,
                $"BossDamagePatch.Prefix(__instance={__instance}, hit={hit})");
        }

        try
        {
            BossKillTracker.BeginDamage(__instance, hit);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossKillPatches.26: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not start boss damage tracking.", ex);
        }
    }

    private static void Postfix(Character __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossDamagePatch.Postfix", Number22, $"BossDamagePatch.Postfix(__instance={__instance})");
        }

        try
        {
            BossKillTracker.EndDamage(__instance);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossKillPatches.40: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not track boss damage.", ex);
        }
    }
}

/// <summary>
///     Fallback boss-death trigger for deaths that do not pass through RPC_Damage.
/// </summary>
[HarmonyPatch(typeof(Character), "OnDeath")]
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class BossOnDeathPatch
{
    private const double Number2 = 2d;

    private static void Prefix(Character __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossOnDeathPatch.Prefix", Number2, $"BossOnDeathPatch.Prefix(__instance={__instance})");
        }

        try
        {
            BossKillTracker.OnNativeDeath(__instance);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossKillPatches.61: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not process boss death.", ex);
        }
    }
}
