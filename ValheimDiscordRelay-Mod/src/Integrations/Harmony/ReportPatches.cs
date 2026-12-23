// ReportPatches.cs - Measures the health each hit removes from a creature, and who hit it. ...

using System;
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
internal static class ReportDamagePatch
{
    private const double LogSeconds = 2d;

    internal static void Prefix(Character __instance, HitData hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportDamagePatch.Prefix", LogSeconds,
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

    internal static void Postfix(Character __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportDamagePatch.Postfix", LogSeconds, $"ReportDamagePatch.Postfix(__instance={__instance}" +
                                                                  $")");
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
internal static class ReportCharacterDeathPatch
{
    private const double LogSeconds = 2d;

    internal static void Prefix(Character __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportCharacterDeathPatch.Prefix", LogSeconds,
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
