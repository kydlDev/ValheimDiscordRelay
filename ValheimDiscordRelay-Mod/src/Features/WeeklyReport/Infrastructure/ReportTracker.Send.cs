// ReportTracker.Send.cs - Returns false when the event could not be sent (no connection to a server)

using System;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
internal static partial class ReportTracker
{
    /// <summary>Returns false when the event could not be sent (no connection to a server).</summary>
    private static bool SendHighestHit(string player, float damage, string weapon, string enemy)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.SendHighestHit", Number2,
                $"ReportTracker.SendHighestHit(player={player}, damage={damage}, weapon={weapon}, enemy={enemy})");
        }

        var package = new ZPackage();
        package.Write(ReportProtocol.ProtocolVersion);
        package.Write(ReportProtocol.EventHighestHit);
        package.Write(weapon ?? string.Empty);
        package.Write(enemy ?? string.Empty);
        package.Write(player ?? string.Empty);
        package.Write(damage);
        {
            bool sendToServer = SendToServer(ReportProtocol.EventRpcName, package);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.SendHighestHit:23", Number2,
                    $"ReportTracker.SendHighestHit: returns {sendToServer} (line 23)");
            }

            return sendToServer;
        }
    }

    /// <summary>Returns false when the event could not be sent (no connection to a server).</summary>
    private static bool SendMobHit(string prefab, string enemy, string player, float damage)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.SendMobHit", Number2,
                $"ReportTracker.SendMobHit(prefab={prefab}, enemy={enemy}, player={player}, damage={damage})");
        }

        var package = new ZPackage();
        package.Write(ReportProtocol.ProtocolVersion);
        package.Write(ReportProtocol.EventMobHit);
        package.Write(prefab ?? string.Empty);
        package.Write(enemy ?? string.Empty);
        package.Write(player ?? string.Empty);
        package.Write(damage);
        {
            bool sendToServer = SendToServer(ReportProtocol.EventRpcName, package);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.SendMobHit:37", Number2,
                    $"ReportTracker.SendMobHit: returns {sendToServer} (line 37)");
            }

            return sendToServer;
        }
    }

    /// <summary>Returns false when the event could not be sent (no connection to a server).</summary>
    private static bool SendBossHit(string instanceKey, float damage, string weapon, string player)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.SendBossHit", Number2,
                $"ReportTracker.SendBossHit(instanceKey={instanceKey}, damage={damage}, weapon={weapon}, " +
                $"player={player})");
        }

        var package = new ZPackage();
        package.Write(ReportProtocol.ProtocolVersion);
        package.Write(ReportProtocol.EventBossHit);
        package.Write(instanceKey ?? string.Empty);
        package.Write(weapon ?? string.Empty);
        package.Write(player ?? string.Empty);
        package.Write(damage);
        {
            bool sendToServer = SendToServer(ReportProtocol.EventRpcName, package);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.SendBossHit:51", Number2,
                    $"ReportTracker.SendBossHit: returns {sendToServer} (line 51)");
            }

            return sendToServer;
        }
    }

    /// <summary>
    ///     The finishing hit of a death: key = damage type, bossName = cause of death, killer = the killer's prefab
    ///     name (empty for the environment), so the server files the hit under exactly the name it gave the death (see
    ///     ReportStats.RecordDeathHit).
    /// </summary>
    private static void SendDeathHit(string cause, string damageType, float damage, string killerPrefab)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.SendDeathHit", Number2,
                $"ReportTracker.SendDeathHit(cause={cause}, damageType={damageType}, damage={damage}, " +
                $"killerPrefab={killerPrefab})");
        }

        var package = new ZPackage();
        package.Write(ReportProtocol.ProtocolVersion);
        package.Write(ReportProtocol.EventDeathHit);
        package.Write(damageType ?? string.Empty);
        package.Write(cause ?? string.Empty);
        package.Write(killerPrefab ?? string.Empty);
        package.Write(damage);
        SendToServer(ReportProtocol.EventRpcName, package);
    }

    private static void SendEvent(int kind, string key, string bossName, string killer)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.SendEvent", Number2,
                $"ReportTracker.SendEvent(kind={kind}, key={key}, bossName={bossName}, killer={killer})");
        }

        var package = new ZPackage();
        package.Write(ReportProtocol.ProtocolVersion);
        package.Write(kind);
        package.Write(key ?? string.Empty);
        package.Write(bossName ?? string.Empty);
        package.Write(killer ?? string.Empty);

        SendToServer(ReportProtocol.EventRpcName, package);
    }

    /// <summary>True when there is a server peer a report could be sent to right now.</summary>
    private static bool HasServerConnection()
    {
        try
        {
            {
                bool hasServerConnection = ZNet.instance != null && ZRoutedRpc.instance != null &&
                                           ZNet.instance.GetServerPeer() != null;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.HasServerConnection:90", Number2,
                        $"ReportTracker.HasServerConnection: returns {hasServerConnection} (line 90)");
                }

                return hasServerConnection;
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.Send.91: caught {caught.GetType().FullName}: {caught.Message}");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.HasServerConnection:94", Number2,
                        $"ReportTracker.HasServerConnection: returns false (line 94) - returns {false}");
                }

                return false;
            }
        }
    }

    /// <summary>Returns true when the message was handed to the network layer.</summary>
    private static bool SendToServer(string rpcName, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.SendToServer", Number2,
                $"ReportTracker.SendToServer(rpcName={rpcName}, package={package})");
        }

        try
        {
            if (ZNet.instance == null || ZRoutedRpc.instance == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.SendToServer:105", Number2,
                        $"ReportTracker.SendToServer: returns false (line 105) - inputs (rpcName={rpcName}, " +
                        $"package={package})");
                }

                return false;
            }

            ZNetPeer serverPeer = ZNet.instance.GetServerPeer();
            if (serverPeer == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.SendToServer:109", Number2,
                        $"ReportTracker.SendToServer: returns false (line 109) - inputs (rpcName={rpcName}, " +
                        $"package={package})");
                }

                return false;
            }

            ZRoutedRpc.instance.InvokeRoutedRPC(
                serverPeer.m_uid,
                rpcName, package);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.SendToServer:115", Number2,
                        $"ReportTracker.SendToServer: returns true (line 115) - inputs (rpcName={rpcName}, " +
                        $"package={package})");
                }

                return true;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.Send.117: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not send a report to the server.", ex);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.SendToServer:120", Number2,
                        $"ReportTracker.SendToServer: returns false (line 120) - inputs (rpcName={rpcName}, " +
                        $"package={package})");
                }

                return false;
            }
        }
    }
}
