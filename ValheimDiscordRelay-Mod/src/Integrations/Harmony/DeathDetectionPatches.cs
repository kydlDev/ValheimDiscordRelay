// DeathDetectionPatches.cs - Patches every overload of Game.Logout/Game.Shutdown to mark session teardown

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Capture;
using ClientCaptureService = ValheimDiscordRelay.Shared.Capture.ClientCaptureService;

namespace ValheimDiscordRelay.Integrations.Harmony;

/// <summary>
///     Patches every overload of Game.Logout/Game.Shutdown to mark session teardown.
/// </summary>
[HarmonyPatch]
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3353:Unchanged local variables should be \"const\"",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S3011:Reflection should not be used to increase accessibility of classes, methods, or fields",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class GameSessionShutdownPatch
{
    private const double Number24 = 2d;

    private static IEnumerable<MethodBase> TargetMethods()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"GameSessionShutdownPatch.TargetMethods: scanning {typeof(Game).FullName} for Logout / Shutdown");
        }

        BindingFlags flags =
            BindingFlags.Instance |
            BindingFlags.Static |
            BindingFlags.Public |
            BindingFlags.NonPublic;

        foreach (string name in new[] { "Logout", "Shutdown" })
        {
            foreach (MethodBase method in typeof(Game).GetMethods(flags))
            {
                if (method.Name == name)
                {
                    yield return method;
                }
            }
        }
    }

    private static void Prefix(MethodBase __originalMethod)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("GameSessionShutdownPatch.Prefix", Number24,
                $"GameSessionShutdownPatch.Prefix(__originalMethod={__originalMethod})");
        }

        try
        {
            string methodName = __originalMethod == null
                ? "unknown"
                : __originalMethod.Name;

            SessionLifecycle.MarkTearingDown(methodName);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"DeathDetectionPatches.46: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not mark game session teardown.", ex);
        }

        try
        {
            // Leaving right after a boss kill: send the held-back announcement now rather than lose it.
            BossKillTracker.FlushDeferredDeaths();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"DeathDetectionPatches.57: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not flush the pending boss announcement.", ex);
        }

        try
        {
            // Leaving the game: send the weekly-report numbers still waiting in the batch.
            ReportTracker.FlushNow();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"DeathDetectionPatches.68: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not flush the pending report batch.", ex);
        }
    }
}

/// <summary>
///     Catches local-player death via health reaching zero, regardless of the HitData path.
/// </summary>
[HarmonyPatch(typeof(Character), "SetHealth")]
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class PlayerDeathStatePatch
{
    private const double Number23 = 2d;

    private static void Postfix(Character __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("PlayerDeathStatePatch.Postfix", Number23,
                $"PlayerDeathStatePatch.Postfix(__instance={__instance})");
        }

        try
        {
            var player = __instance as Player;
            if (player == null || player != Player.m_localPlayer)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("PlayerDeathStatePatch.Postfix:86", Number23,
                        $"PlayerDeathStatePatch.Postfix: returns (line 86) - inputs (__instance={__instance})");
                }

                return;
            }

            ValheimDiscordRelayPlugin.CaptureService?.CheckLocalPlayerDeath(player);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"DeathDetectionPatches.93: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not process player death state.", ex);
        }
    }
}

/// <summary>
///     Catches local-player death via Valheim's own single-fire OnDeath signal.
/// </summary>
[HarmonyPatch(typeof(Player), "OnDeath")]
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class PlayerOnDeathPatch
{
    private const double Number22 = 2d;

    private static void Prefix(Player __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("PlayerOnDeathPatch.Prefix", Number22, $"PlayerOnDeathPatch.Prefix(__instance={__instance})");
        }

        try
        {
            if (__instance == null || __instance != Player.m_localPlayer)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("PlayerOnDeathPatch.Prefix:109", Number22,
                        $"PlayerOnDeathPatch.Prefix: returns (line 109) - inputs (__instance={__instance})");
                }

                return;
            }

            ValheimDiscordRelayPlugin.CaptureService?.CheckLocalPlayerDeath(__instance, true);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"DeathDetectionPatches.117: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not process Player.OnDeath.", ex);
        }
    }
}

[HarmonyPatch(typeof(Character), "Damage")]
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class PlayerDamagePatch
{
    private const double Number2 = 2d;

    private static void Postfix(Character __instance, HitData hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("PlayerDamagePatch.Postfix", Number2,
                $"PlayerDamagePatch.Postfix(__instance={__instance}, hit={hit})");
        }

        try
        {
            var player = __instance as Player;
            if (player == null || player != Player.m_localPlayer)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("PlayerDamagePatch.Postfix:130", Number2,
                        $"PlayerDamagePatch.Postfix: returns (line 130) - inputs (__instance={__instance}, hit={hit})");
                }

                return;
            }

            ClientCaptureService service = ValheimDiscordRelayPlugin.CaptureService;
            if (service != null)
            {
                service.RecordLocalPlayerHit(hit);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"DeathDetectionPatches.141: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not track local player damage.", ex);
        }
    }
}
