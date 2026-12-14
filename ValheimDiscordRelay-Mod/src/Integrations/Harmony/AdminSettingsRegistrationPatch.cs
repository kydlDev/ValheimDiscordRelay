// AdminSettingsRegistrationPatch.cs - Starts the admin channel for each world / connection

using System;
using System.Diagnostics.CodeAnalysis;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Integrations.Harmony;

/// <summary>Starts the admin channel for each world / connection.</summary>
[HarmonyPatch(typeof(Game), "Start")]
internal static class AdminSettingsRegistrationPatch
{
    internal static void Postfix()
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
