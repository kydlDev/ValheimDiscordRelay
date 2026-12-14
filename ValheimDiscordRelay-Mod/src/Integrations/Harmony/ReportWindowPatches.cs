// ReportWindowPatches.cs - Registers the snapshot reply handler once the game (and with it the routed-RPC object ...

using System;
using System.Diagnostics.CodeAnalysis;
using HarmonyLib;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;
using ValheimDiscordRelay.Presentation.Report;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Integrations.Harmony;
// Harmony patches for the in-game report window. Each one only does something while the window is open, so they cost
// nothing the rest of the time. They are applied one by one by the plugin (a failing patch must not stop the others,
// and must never stop the rest of the mod from loading).

/// <summary>
///     Registers the snapshot reply handler once the game (and with it the routed-RPC object of this connection)
///     exists.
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
internal static class ReportWindowRpcRegistrationPatch
{
    private const double Number26 = 2d;

    private static void Postfix()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindowRpcRegistrationPatch.Postfix", Number26,
                $"ReportWindowRpcRegistrationPatch.Postfix: ZRoutedRpc present={ZRoutedRpc.instance != null}");
        }

        try
        {
            ReportWindowRpc.Register();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindowPatches.26: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not register the report window RPC.", ex);
        }
    }
}

/// <summary>
///     While the window is open the player does not walk, look around or swing a weapon (like with the inventory).
/// </summary>
[HarmonyPatch(typeof(PlayerController), "TakeInput")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class ReportWindowBlockControllerPatch
{
    private const double Number25 = 2d;

    private static void Postfix(ref bool __result)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindowBlockControllerPatch.Postfix", Number25,
                $"ReportWindowBlockControllerPatch.Postfix(__result={__result})");
        }

        if (ReportWindow.IsOpen)
        {
            __result = false;
        }
    }
}

/// <summary>
///     Same for the player's own actions (hotbar, interact, ...).
/// </summary>
[HarmonyPatch(typeof(Player), "TakeInput")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class ReportWindowBlockPlayerPatch
{
    private const double Number24 = 2d;

    private static void Postfix(ref bool __result)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindowBlockPlayerPatch.Postfix", Number24,
                $"ReportWindowBlockPlayerPatch.Postfix(__result={__result})");
        }

        if (ReportWindow.IsOpen)
        {
            __result = false;
        }
    }
}

/// <summary>
///     The game hides and locks the mouse cursor while playing. While the window is open the cursor has to be free.
/// </summary>
[HarmonyPatch(typeof(GameCamera), "UpdateMouseCapture")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class ReportWindowCursorPatch
{
    private const double Number23 = 2d;

    private static bool Prefix()
    {
        if (!ReportWindow.IsOpen)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindowCursorPatch.Prefix:71", Number23,
                    $"ReportWindowCursorPatch.Prefix: returns true (line 71) - when !ReportWindow.IsOpen: " +
                    $"ReportWindow.IsOpen={ReportWindow.IsOpen}");
            }

            return true;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindowCursorPatch.Prefix:75", Number23,
                    $"ReportWindowCursorPatch.Prefix: returns false (line 75) - returns {false}");
            }

            return false;
        }
    }
}

/// <summary>
///     Escape closes the window instead of opening the game menu.
/// </summary>
[HarmonyPatch(typeof(Menu), "Update")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class ReportWindowEscapePatch
{
    private const double Number22 = 2d;

    private static bool Prefix()
    {
        if (!ReportWindow.IsOpen)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindowEscapePatch.Prefix:89", Number22,
                    $"ReportWindowEscapePatch.Prefix: returns true (line 89) - when !ReportWindow.IsOpen: " +
                    $"ReportWindow.IsOpen={ReportWindow.IsOpen}");
            }

            return true;
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            ReportWindow.Close();
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindowEscapePatch.Prefix:94", Number22,
                        $"ReportWindowEscapePatch.Prefix: returns false (line 94) - returns {false}");
                }

                return false;
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindowEscapePatch.Prefix:97", Number22,
                    $"ReportWindowEscapePatch.Prefix: returns true (line 97) - returns {true}");
            }

            return true;
        }
    }
}

/// <summary>
///     Scrolling a list in the window must not also zoom the camera. (Best effort: the window's own scrolling does not
///     use this value, it reads UI Toolkit's wheel event directly.)
/// </summary>
[HarmonyPatch(typeof(ZInput), "GetMouseScrollWheel")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class ReportWindowScrollPatch
{
    private const double Number2 = 2d;

    private static void Postfix(ref float __result)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindowScrollPatch.Postfix", Number2,
                $"ReportWindowScrollPatch.Postfix(__result={__result})");
        }

        if (ReportWindow.IsOpen)
        {
            __result = 0f;
        }
    }
}
