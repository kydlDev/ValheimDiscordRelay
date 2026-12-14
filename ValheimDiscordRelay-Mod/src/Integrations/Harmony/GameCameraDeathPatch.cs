// GameCameraDeathPatch.cs - Runs the death camera right after Valheim has positioned the camera for the frame

using System.Diagnostics.CodeAnalysis;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

namespace ValheimDiscordRelay.Integrations.Harmony;

/// <summary>
///     Runs the death camera right after Valheim has positioned the camera for the frame.
/// </summary>
[HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class GameCameraDeathPatch
{
    private const double Number2 = 2d;

    private static void Postfix(GameCamera __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("GameCameraDeathPatch.Postfix", Number2,
                $"GameCameraDeathPatch.Postfix(__instance={__instance})");
        }

        DeathCamera.Apply(__instance);
    }
}
