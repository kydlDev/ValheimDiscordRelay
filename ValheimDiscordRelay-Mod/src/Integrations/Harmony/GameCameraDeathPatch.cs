using HarmonyLib;
using ValheimDiscordRelay.Core;
using KydlCore.Common;

namespace ValheimDiscordRelay.Client;

/// <summary>
/// Runs the death camera right after Valheim has positioned the camera for the frame.
/// </summary>
[HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
internal static class GameCameraDeathPatch
{
    private static void Postfix(GameCamera __instance)
    {
        if (RuleLog.IsOn()) ModLog.Every("GameCameraDeathPatch.Postfix", 2d, $"GameCameraDeathPatch.Postfix(__instance={__instance})");
        DeathCamera.Apply(__instance);
    }
}
