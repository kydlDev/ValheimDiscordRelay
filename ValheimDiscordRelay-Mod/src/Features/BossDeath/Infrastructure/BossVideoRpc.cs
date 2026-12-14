// BossVideoRpc.cs - Wire code for [Boss Death] Server - Video Source = Last Attacker. The boss video is ...

using System;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Capture;

namespace ValheimDiscordRelay.Features.BossDeath.Infrastructure;

/// <summary>
///     Wire code for [Boss Death] Server - Video Source = Last Attacker. The boss video is cut from the screen frames
///     of the game that records it, and only the game that OWNS the boss knows when it dies. To get the video from the
///     player who landed the last hit, the owner asks that player's game to record it. Both messages are routed RPCs,
///     so they travel client -> server -> client; the server needs no special handling for them. Owner -> Attacker
///     BossVideoRequest (kind 0 = please record, kind 1 = cancel, I used my own video) Attacker -> Owner BossVideoReply
///     (0 = declined, 1 = accepted, 2 = video encoded and about to upload) The decisions themselves live in
///     BossKillTracker (owner side) and ClientCaptureService.BossVideo (attacker side). Nothing here is trusted
///     blindly: unknown protocol versions are dropped, and a reply only counts when it comes from the player that was
///     asked.
/// </summary>
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S3358:Ternary operators should not be nested",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class BossVideoRpc
{
    private const double Number2 = 2d;

    private const int KindRequest = 0;
    private const int KindCancel = 1;

    internal const int StatusDeclined = 0;
    internal const int StatusAccepted = 1;
    internal const int StatusReady = 2;

    private const int MaxKeyChars = 64;
    private const int MaxNameChars = 64;

    private static ZRoutedRpc _registeredOn;

    /// <summary>
    ///     Registers the handlers on the current ZRoutedRpc (a new one exists for every connection). Safe to call
    ///     repeatedly. A dedicated server only ever owns bosses, it never records, so it gets the reply handler but not
    ///     the request one.
    /// </summary>
    internal static void Register()
    {
        ZRoutedRpc rpc = ZRoutedRpc.instance;
        if (rpc == null || ReferenceEquals(rpc, _registeredOn))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossVideoRpc.Register:46", Number2,
                    $"BossVideoRpc.Register: returns (line 46) - when rpc == null || ReferenceEquals(rpc, " +
                    $"_registeredOn): rpc={rpc}, _registeredOn={_registeredOn}");
            }

            return;
        }

        rpc.Register<ZPackage>(RelayProtocol.BossVideoReplyRpcName, OnReply);

        bool dedicated = ZNet.instance != null && ZNet.instance.IsDedicated();
        if (!dedicated)
        {
            rpc.Register<ZPackage>(RelayProtocol.BossVideoRequestRpcName, OnRequest);
        }

        _registeredOn = rpc;
        RelayDiagnostics.Debug("Registered boss video RPCs" + (dedicated ? " (reply only, dedicated server)." : "."));
    }

    // ---------------------------------------------------------------- sending

    /// <summary>
    ///     Asks the player with this peer id to record the boss video. Returns false if it could not be sent.
    /// </summary>
    internal static bool SendRequest(long target, string key, string prefab, string hoverName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossVideoRpc.SendRequest", Number2,
                $"BossVideoRpc.SendRequest(target={target}, key={key}, prefab={prefab}, hoverName={hoverName})");
        }

        var package = new ZPackage();
        package.Write(RelayProtocol.ProtocolVersion);
        package.Write(KindRequest);
        package.Write(key ?? string.Empty);
        package.Write(prefab ?? string.Empty);
        package.Write(hoverName ?? string.Empty);

        {
            bool sendRequest = Send(target, RelayProtocol.BossVideoRequestRpcName, package);
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossVideoRpc.SendRequest:71", Number2,
                    $"BossVideoRpc.SendRequest: returns {sendRequest} (line 71)");
            }

            return sendRequest;
        }
    }

    /// <summary>
    ///     Tells a player who accepted (or may still accept) that the owner is using its own video after all.
    /// </summary>
    internal static void SendCancel(long target, string key)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossVideoRpc.SendCancel", Number2, $"BossVideoRpc.SendCancel(target={target}, key={key})");
        }

        var package = new ZPackage();
        package.Write(RelayProtocol.ProtocolVersion);
        package.Write(KindCancel);
        package.Write(key ?? string.Empty);
        package.Write(string.Empty);
        package.Write(string.Empty);

        Send(target, RelayProtocol.BossVideoRequestRpcName, package);
    }

    /// <summary>Answers the boss owner. Must be called on the main thread.</summary>
    internal static void SendReply(long owner, string key, int status)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossVideoRpc.SendReply", Number2,
                $"BossVideoRpc.SendReply(owner={owner}, key={key}, status={status})");
        }

        var package = new ZPackage();
        package.Write(RelayProtocol.ProtocolVersion);
        package.Write(key ?? string.Empty);
        package.Write(status);

        Send(owner, RelayProtocol.BossVideoReplyRpcName, package);
    }

    private static bool Send(long target, string rpcName, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossVideoRpc.Send", Number2,
                $"BossVideoRpc.Send(target={target}, rpcName={rpcName}, package={package})");
        }

        try
        {
            if (ZRoutedRpc.instance == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossVideoRpc.Send:106", Number2,
                        $"BossVideoRpc.Send: returns false (line 106) - inputs (target={target}, rpcName={rpcName}, " +
                        $"package={package})");
                }

                return false;
            }

            ZRoutedRpc.instance.InvokeRoutedRPC(target, rpcName, package);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossVideoRpc.Send:109", Number2,
                        $"BossVideoRpc.Send: returns true (line 109) - inputs (target={target}, rpcName={rpcName}, " +
                        $"package={package})");
                }

                return true;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossVideoRpc.110: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not send a boss video message.", ex);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossVideoRpc.Send:114", Number2,
                        $"BossVideoRpc.Send: returns false (line 114) - inputs (target={target}, rpcName={rpcName}, " +
                        $"package={package})");
                }

                return false;
            }
        }
    }

    // ---------------------------------------------------------------- receiving

    /// <summary>
    ///     Attacker side: the boss owner asks this game to record the boss video (or cancels an earlier request).
    /// </summary>
    private static void OnRequest(long sender, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"BossVideoRpc.OnRequest(sender={sender}, package={package})");
        }

        try
        {
            if (package.ReadInt() != RelayProtocol.ProtocolVersion)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"BossVideoRpc.OnRequest: returns (line 129) - inputs (sender={sender}, package={package})");
                }

                return;
            }

            int kind = package.ReadInt();
            string key = RelayProtocol.ReadSafeString(package, MaxKeyChars);
            string prefab = RelayProtocol.ReadSafeString(package, MaxNameChars);
            string hoverName = RelayProtocol.ReadSafeString(package, MaxNameChars);

            if (key.Length == 0 || sender == 0)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"BossVideoRpc.OnRequest: returns (line 137) - inputs (sender={sender}, package={package})");
                }

                return;
            }

            if (kind == KindCancel)
            {
                BossKillTracker.MarkRemoteCancelled(key);
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"BossVideoRpc.OnRequest: returns (line 142) - inputs (sender={sender}, " +
                            $"package={package})");
                    }

                    return;
                }
            }

            if (kind != KindRequest)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"BossVideoRpc.OnRequest: returns (line 146) - inputs (sender={sender}, package={package})");
                }

                return;
            }

            bool accepted = TryAccept(sender, key, prefab, hoverName);
            SendReply(sender, key, accepted ? StatusAccepted : StatusDeclined);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossVideoRpc.151: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Failed to process a boss video request.", ex);
        }
    }

    private static bool TryAccept(long owner, string key, string prefab, string hoverName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"BossVideoRpc.TryAccept(owner={owner}, key={key}, prefab={prefab}, hoverName={hoverName})");
        }

        if (!BossConfig.ClientOn || !BossConfig.On)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"BossVideoRpc.TryAccept: returns false (line 161) - inputs (owner={owner}, key={key}, " +
                    $"prefab={prefab}, hoverName={hoverName})");
            }

            return false;
        }

        ClientCaptureService capture = ValheimDiscordRelayPlugin.CaptureService;
        if (capture == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"BossVideoRpc.TryAccept: returns false (line 165) - inputs (owner={owner}, key={key}, " +
                    $"prefab={prefab}, hoverName={hoverName})");
            }

            return false;
        }

        BossInfo info;
        BossCatalog.TryGet(prefab, out info);

        string name = BossCatalog.StripTags(hoverName);
        string displayName = info != null ? info.DisplayName : name.Length > 0 ? name : prefab;

        bool accepted = capture.BeginBossVideo(displayName, info != null ? info.AvatarUrl : null, key, owner);

        RelayDiagnostics.Info(accepted
            ? "The boss owner asked for the video of '" + displayName + "' (you landed the last hit); recording it."
            : "The boss owner asked for the video of '" + displayName +
              "', but this game cannot record it; the owner's video will be used.");

        {
            bool tryAccept = accepted;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"BossVideoRpc.TryAccept: returns {tryAccept} (line 179)");
            }

            return tryAccept;
        }
    }

    /// <summary>
    ///     Owner side: the player we asked answered. Only the player that was asked is believed.
    /// </summary>
    private static void OnReply(long sender, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"BossVideoRpc.OnReply(sender={sender}, package={package})");
        }

        try
        {
            if (package.ReadInt() != RelayProtocol.ProtocolVersion)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"BossVideoRpc.OnReply: returns (line 191) - inputs (sender={sender}, package={package})");
                }

                return;
            }

            string key = RelayProtocol.ReadSafeString(package, MaxKeyChars);
            int status = package.ReadInt();

            if (key.Length == 0)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"BossVideoRpc.OnReply: returns (line 197) - inputs (sender={sender}, package={package})");
                }

                return;
            }

            BossKillTracker.OnRemoteReply(sender, key, status);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossVideoRpc.202: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Failed to process a boss video reply.", ex);
        }
    }
}
