// GameCameraDeathPatch.cs - Runs the death camera right after Valheim has positioned the camera for the frame

using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

namespace ValheimDiscordRelay.Integrations.Harmony;

/// <summary>
///     Runs the death camera right after Valheim has positioned the camera for the frame.
/// </summary>
[HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
internal static class GameCameraDeathPatch
{
    private const double LogSeconds = 2d;

    internal static void Postfix(GameCamera __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("GameCameraDeathPatch.Postfix", LogSeconds,
                $"GameCameraDeathPatch.Postfix(__instance={__instance})");
        }

        DeathCamera.Apply(__instance);
    }
}
