// LifecyclePatches.cs - Game Start Patch

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.PlayerNotifications.Infrastructure;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Integrations.Harmony;

[HarmonyPatch(typeof(Game), "Start")]
internal static class GameStartPatch
{
    private const double Number25 = 2d;

    internal static void Postfix()
    {
        try
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("GameStartPatch.Postfix:20", Number25,
                        $"GameStartPatch.Postfix: returns (line 20) - when ZNet.instance == null || " +
                        $"!ZNet.instance.IsServer(): ZNet.instance={ZNet.instance}");
                }

                return;
            }

            ServerRelay.RegisterRpc();
            ServerRelay.NotifyServerLifecycle(ServerIdentity.ConsumeCleanShutdownMarker() ? "restart" : "up");
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"LifecyclePatches.24: caught {ex.GetType().FullName}: {ex.Message}");
            }

            // Never let the relay break the game's own startup.
            RelayDiagnostics.Error("Could not start the server relay.", ex);
        }
    }
}

[HarmonyPatch]
internal static class GameShutdownPatch
{
    private const double Number24 = 2d;

    internal static IEnumerable<MethodBase> TargetMethods()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"GameShutdownPatch.TargetMethods: scanning {typeof(Game).FullName} for Shutdown");
        }

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                                   BindingFlags.NonPublic;
        foreach (MethodBase method in typeof(Game).GetMethods(flags))
        {
            if (method.Name == "Shutdown")
            {
                yield return method;
            }
        }
    }

    internal static void Prefix()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("GameShutdownPatch.Prefix", Number24,
                $"GameShutdownPatch.Prefix: server={ZNet.instance != null && ZNet.instance.IsServer()}");
        }

        try
        {
            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                // Everybody is about to disappear: that is the server going down, not a wave of players leaving.
                PlayerNotifications.MarkShuttingDown();
                ReportScheduler.OnServerShutdown();

                ServerRelay.NotifyServerLifecycle("down");
                ServerIdentity.WriteCleanShutdownMarker();
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"LifecyclePatches.62: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not process server shutdown notification.", ex);
        }
    }
}

/// <summary>
///     A world hosted from Valheim's own menu ends with Game.Logout rather than Game.Shutdown. The connected players
///     are disconnected as part of it, which must not be announced as each of them leaving.
/// </summary>
[HarmonyPatch]
internal static class GameLogoutPatch
{
    private const double Number23 = 2d;

    internal static IEnumerable<MethodBase> TargetMethods()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"GameLogoutPatch.TargetMethods: scanning {typeof(Game).FullName} for Logout");
        }

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                                   BindingFlags.NonPublic;
        foreach (MethodBase method in typeof(Game).GetMethods(flags))
        {
            if (method.Name == "Logout")
            {
                yield return method;
            }
        }
    }

    internal static void Prefix()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("GameLogoutPatch.Prefix", Number23,
                $"GameLogoutPatch.Prefix: server={ZNet.instance != null && ZNet.instance.IsServer()}");
        }

        try
        {
            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                PlayerNotifications.MarkShuttingDown();
                ReportScheduler.OnServerShutdown();
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"LifecyclePatches.99: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not process game logout.", ex);
        }
    }
}

/// <summary>
///     Fires when the game drops a connected player (Log Out, quit to desktop, lost connection, kick). This is what
///     produces the "had to leave us" message on both dedicated servers and worlds hosted from Valheim's own menu.
/// </summary>
[HarmonyPatch(typeof(ZNet), nameof(ZNet.Disconnect), typeof(ZNetPeer))]
internal static class ZNetDisconnectPatch
{
    private const double Number22 = 2d;

    internal static void Prefix(ZNetPeer peer)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ZNetDisconnectPatch.Prefix", Number22, $"ZNetDisconnectPatch.Prefix(peer={peer})");
        }

        PlayerNotifications.OnPeerDisconnected(peer);
    }
}

/// <summary>
///     The ZNet itself is closing (the server is stopping, or the host of a game-hosted world is leaving). Every
///     connected player is dropped as part of it, which must not be announced as each of them leaving.
/// </summary>
[HarmonyPatch]
internal static class ZNetShutdownPatch
{
    private const double Number2 = 2d;

    internal static IEnumerable<MethodBase> TargetMethods()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ZNetShutdownPatch.TargetMethods: scanning {typeof(ZNet).FullName} for Shutdown / " +
                $"ShutdownWithoutSave");
        }

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                                   BindingFlags.NonPublic;
        foreach (MethodBase method in typeof(ZNet).GetMethods(flags))
        {
            if (method.Name == "Shutdown" || method.Name == "ShutdownWithoutSave")
            {
                yield return method;
            }
        }
    }

    internal static void Prefix()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ZNetShutdownPatch.Prefix", Number2,
                $"ZNetShutdownPatch.Prefix: server={ZNet.instance != null && ZNet.instance.IsServer()}");
        }

        try
        {
            if (ZNet.instance != null && ZNet.instance.IsServer())
            {
                PlayerNotifications.MarkShuttingDown();
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"LifecyclePatches.147: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not process ZNet shutdown.", ex);
        }
    }
}
