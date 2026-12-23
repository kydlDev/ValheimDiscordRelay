// ReportWindowRpc.cs - Client side of the in-game report window's network traffic: asks the server for the ...

using System;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Presentation.Report;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>
///     Client side of the in-game report window's network traffic: asks the server for the current numbers and hands
///     the answer to the window. Window -> Server SnapshotRequest (just the protocol version) Server -> Window
///     SnapshotReply (see ReportSnapshotCodec) Server -> Game PeriodReset (a new statistics period started; see
///     ReportTracker.OnPeriodReset) When this game IS the server (the host of a world hosted from Valheim's own menu)
///     nothing is sent: the numbers are read straight from ReportStats.
/// </summary>
internal static class ReportWindowRpc
{
    private const double LogSeconds = 2d;

    private static ZRoutedRpc _registeredOn;

    /// <summary>
    ///     Registers the reply handler on the current ZRoutedRpc (a new one exists for every connection). Safe to call
    ///     repeatedly. A dedicated server never opens the window, so it does not register it.
    /// </summary>
    internal static void Register()
    {
        ZRoutedRpc rpc = ZRoutedRpc.instance;
        if (rpc == null || ReferenceEquals(rpc, _registeredOn))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindowRpc.Register:31", LogSeconds,
                    $"ReportWindowRpc.Register: returns (line 31) - when rpc == null || ReferenceEquals(rpc, " +
                    $"_registeredOn): rpc={rpc}, _registeredOn={_registeredOn}");
            }

            return;
        }

        if (ZNet.instance != null && ZNet.instance.IsDedicated())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindowRpc.Register:34", LogSeconds,
                    $"ReportWindowRpc.Register: returns (line 34) - when ZNet.instance != null && " +
                    $"ZNet.instance.IsDedicated(): ZNet.instance={ZNet.instance}");
            }

            return;
        }

        rpc.Register<ZPackage>(ReportProtocol.SnapshotReplyRpcName, OnReply);
        rpc.Register<ZPackage>(ReportProtocol.PeriodResetRpcName, OnPeriodReset);
        _registeredOn = rpc;

        // A new connection: this game knows nothing about what the server has recorded for the players it reports.
        ReportTracker.ResetBestHitMemory();

        RelayDiagnostics.Debug("[Report] Registered RPCs " + ReportProtocol.SnapshotReplyRpcName + " and " +
                               ReportProtocol.PeriodResetRpcName);
    }

    /// <summary>
    ///     Asks for the current numbers. The answer arrives later through ReportWindow.Receive (at once when this game
    ///     is the server). Returns false if the request could not be sent, e.g. there is no connection.
    /// </summary>
    internal static bool RequestSnapshot()
    {
        bool asked = false;
        try
        {
            ZNet znet = ZNet.instance;
            if (znet != null && znet.IsServer())
            {
                ReportWindow.Receive(ReportSnapshotCodec.BuildCurrent());
                asked = true;
            }
            else
            {
                asked = AskServer(znet == null ? null : znet.GetServerPeer());
            }
        }
        catch (Exception ex)
        {
            RuleLog.Verbose($"ReportWindowRpc.RequestSnapshot: caught {ex.GetType().FullName}: {ex.Message}");
            RelayDiagnostics.Error("[Report] Could not ask the server for the weekly report.", ex);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindowRpc.RequestSnapshot", LogSeconds,
                $"ReportWindowRpc.RequestSnapshot: returns {asked}");
        }

        return asked;
    }

    private static bool AskServer(ZNetPeer serverPeer)
    {
        bool canAsk = serverPeer != null && ZRoutedRpc.instance != null;
        if (canAsk)
        {
            var package = new ZPackage();
            package.Write(ReportProtocol.ProtocolVersion);
            ZRoutedRpc.instance.InvokeRoutedRPC(serverPeer.m_uid, ReportProtocol.SnapshotRequestRpcName, package);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindowRpc.AskServer", LogSeconds,
                $"ReportWindowRpc.AskServer: peer={serverPeer}: returns {canAsk}");
        }

        return canAsk;
    }

    /// <summary>
    ///     True when the routed message really comes from the server this game is connected to. Replies and period
    ///     resets only ever come from the server; a message from any other peer is ignored. A game that is itself the
    ///     server (a world hosted from Valheim's own menu) reads its numbers directly and accepts none.
    /// </summary>
    private static bool IsFromServer(long sender)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportWindowRpc.IsFromServer(sender={sender})");
        }

        ZNet znet = ZNet.instance;
        if (znet == null || znet.IsServer())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportWindowRpc.IsFromServer: returns false (line 99) - inputs (sender={sender})");
            }

            return false;
        }

        ZNetPeer serverPeer = znet.GetServerPeer();
        {
            bool isFromServer = serverPeer != null && serverPeer.m_uid == sender;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportWindowRpc.IsFromServer: returns {isFromServer} (line 102)");
            }

            return isFromServer;
        }
    }

    /// <summary>
    ///     The server started a new statistics period. Only the server may send it (IsFromServer); even a forged one
    ///     could do no more than make this game send a few highest hits again, which the server ignores when they are
    ///     not a new best.
    /// </summary>
    private static void OnPeriodReset(long sender, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportWindowRpc.OnPeriodReset(sender={sender}, package={package})");
        }

        try
        {
            if (!IsFromServer(sender))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ReportWindowRpc.OnPeriodReset: returns (line 116) - inputs (sender={sender}, " +
                        $"package={package})");
                }

                return;
            }

            if (package.ReadInt() != ReportProtocol.ProtocolVersion)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ReportWindowRpc.OnPeriodReset: returns (line 119) - inputs (sender={sender}, " +
                        $"package={package})");
                }

                return;
            }

            ReportTracker.OnPeriodReset();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindowRpc.122: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Failed to read the new-period message from the server.", ex);
        }
    }

    /// <summary>
    ///     The server's answer. The window only accepts it shortly after it asked for one.
    /// </summary>
    private static void OnReply(long sender, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportWindowRpc.OnReply(sender={sender}, package={package})");
        }

        try
        {
            if (!IsFromServer(sender))
            {
                RelayDiagnostics.Debug("[Report] Ignored a report reply that did not come from the server (sender " +
                                       sender + ").");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ReportWindowRpc.OnReply: returns (line 140) - inputs (sender={sender}, " +
                            $"package={package})");
                    }

                    return;
                }
            }

            ReportWindow.Receive(ReportSnapshotCodec.Read(package));
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindowRpc.145: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Failed to read the weekly report from the server.", ex);
            ReportWindow.Receive(null);
        }
    }
}
