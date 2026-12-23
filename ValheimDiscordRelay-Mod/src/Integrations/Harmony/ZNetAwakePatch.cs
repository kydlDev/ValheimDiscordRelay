// ZNetAwakePatch.cs - Runs when the world (or the connection to a world) starts, before any player connects, ...

using System;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Integrations.Harmony;

/// <summary>
///     Runs when the world (or the connection to a world) starts, before any player connects, and knows whether this
///     game is the server: that is when the strict version check of <see cref="VersionEnforcement" /> is switched on or
///     off.
/// </summary>
[HarmonyPatch(typeof(ZNet), "Awake")]
internal static class ZNetAwakePatch
{
    private const double LogSeconds = 2d;

    [HarmonyPostfix]
    private static void Postfix(ZNet __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ZNetAwakePatch.Postfix", LogSeconds, $"ZNetAwakePatch.Postfix(__instance={__instance})");
        }

        try
        {
            VersionEnforcement.Apply(__instance.IsServer());
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ZNetAwakePatch.23: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("Could not apply the version check: " + ex.Message);
        }
    }
}
