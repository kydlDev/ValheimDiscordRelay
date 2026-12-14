// AdminSettingsRegistrationPatch.cs - Starts the admin channel for each world / connection

using System;
using System.Diagnostics.CodeAnalysis;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Integrations.Harmony;

/// <summary>Starts the admin channel for each world / connection.</summary>
[HarmonyPatch(typeof(Game), "Start")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class AdminSettingsRegistrationPatch
{
    private static void Postfix()
    {
        try
        {
            AdminSettingsChannel.Register();
        }
        catch (Exception ex)
        {
            ModLog.Error("Could not register the admin settings channel. " + ex);
        }
    }
}
