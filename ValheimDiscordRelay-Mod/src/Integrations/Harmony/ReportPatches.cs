// ReportPatches.cs - Measures the health each hit removes from a creature, and who hit it. ...

using System;
using System.Diagnostics.CodeAnalysis;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Integrations.Harmony;

/// <summary>
///     Measures the health each hit removes from a creature, and who hit it. Character.RPC_Damage only runs on the
///     creature's owner.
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
internal static class ReportDamagePatch
{
    private const double Number22 = 2d;

    private static void Prefix(Character __instance, HitData hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportDamagePatch.Prefix", Number22,
                $"ReportDamagePatch.Prefix(__instance={__instance}, hit={hit})");
        }

        try
        {
            ReportTracker.BeginDamage(__instance, hit);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportPatches.22: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not start damage tracking.", ex);
        }
    }

    private static void Postfix(Character __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportDamagePatch.Postfix", Number22, $"ReportDamagePatch.Postfix(__instance={__instance})");
        }

        try
        {
            ReportTracker.EndDamage(__instance);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportPatches.36: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not finish damage tracking.", ex);
        }
    }
}

/// <summary>
///     Credits the killing blow. A creature killed by the hit being applied is destroyed inside RPC_Damage, so the kill
///     has to be counted here, while the creature can still be read.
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
internal static class ReportCharacterDeathPatch
{
    private const double Number2 = 2d;

    private static void Prefix(Character __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportCharacterDeathPatch.Prefix", Number2,
                $"ReportCharacterDeathPatch.Prefix(__instance={__instance})");
        }

        try
        {
            ReportTracker.OnNativeDeath(__instance);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportPatches.58: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not process a creature death.", ex);
        }
    }
}
