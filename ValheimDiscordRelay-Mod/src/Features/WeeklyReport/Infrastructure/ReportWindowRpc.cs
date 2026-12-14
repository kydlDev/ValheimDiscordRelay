// ReportWindowRpc.cs - Client side of the in-game report window's network traffic: asks the server for the ...

using System;
using System.Diagnostics.CodeAnalysis;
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
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class ReportWindowRpc
{
    private const double Number2 = 2d;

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
                ModLog.Every("ReportWindowRpc.Register:31", Number2,
                    $"ReportWindowRpc.Register: returns (line 31) - when rpc == null || ReferenceEquals(rpc, " +
                    $"_registeredOn): rpc={rpc}, _registeredOn={_registeredOn}");
            }

            return;
        }

        if (ZNet.instance != null && ZNet.instance.IsDedicated())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindowRpc.Register:34", Number2,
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
        try
        {
            ZNet znet = ZNet.instance;
            if (znet == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindowRpc.RequestSnapshot:57", Number2,
                        $"ReportWindowRpc.RequestSnapshot: returns false (line 57) - when znet == null: znet={znet}");
                }

                return false;
            }

            if (znet.IsServer())
            {
                ReportWindow.Receive(ReportSnapshotCodec.BuildCurrent());
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportWindowRpc.RequestSnapshot:62", Number2,
                            $"ReportWindowRpc.RequestSnapshot: returns true (line 62) - returns {true}");
                    }

                    return true;
                }
            }

            if (ZRoutedRpc.instance == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindowRpc.RequestSnapshot:66", Number2,
                        $"ReportWindowRpc.RequestSnapshot: returns false (line 66) - when ZRoutedRpc.instance == " +
                        $"null: ZRoutedRpc.instance={ZRoutedRpc.instance}");
                }

                return false;
            }

            ZNetPeer serverPeer = znet.GetServerPeer();
            if (serverPeer == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindowRpc.RequestSnapshot:70", Number2,
                        $"ReportWindowRpc.RequestSnapshot: returns false (line 70) - when serverPeer == null: " +
                        $"serverPeer={serverPeer}");
                }

                return false;
            }

            var package = new ZPackage();
            package.Write(ReportProtocol.ProtocolVersion);

            ZRoutedRpc.instance.InvokeRoutedRPC(
                serverPeer.m_uid,
                ReportProtocol.SnapshotRequestRpcName, package);

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindowRpc.RequestSnapshot:80", Number2,
                        $"ReportWindowRpc.RequestSnapshot: returns true (line 80) - returns {true}");
                }

                return true;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindowRpc.80: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not ask the server for the weekly report.", ex);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindowRpc.RequestSnapshot:85", Number2,
                        $"ReportWindowRpc.RequestSnapshot: returns false (line 85) - returns {false}");
                }

                return false;
            }
        }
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
