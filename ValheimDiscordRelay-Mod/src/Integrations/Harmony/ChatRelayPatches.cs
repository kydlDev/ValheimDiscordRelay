// ChatRelayPatches.cs - Detects Valheim's own "I have arrived!" shout so it can be intercepted (see ...

using System;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Integrations.Harmony;

/// <summary>
///     Detects Valheim's own "I have arrived!" shout so it can be intercepted (see ChatSendTextPatch). Detection is
///     done here on the client because only the client knows the text in its own language.
/// </summary>
internal static class ArrivalTextDetector
{
    private const double LogSeconds = 2d;

    /// <summary>The game's own text key of the shout.</summary>
    private static readonly string ArrivalToken = "$text_player_arrived";

    /// <summary>
    ///     Checks whether a chat message is Valheim's own localized player-arrived shout.
    /// </summary>
    /// <param name="type">The chat message's talker type.</param>
    /// <param name="text">The chat message text.</param>
    /// <returns>True if this is the native arrival shout.</returns>
    internal static bool IsPlayerArrivedShout(Talker.Type type, string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ArrivalTextDetector.IsPlayerArrivedShout", LogSeconds,
                $"ArrivalTextDetector.IsPlayerArrivedShout(type={type}, text={text})");
        }

        if (type != Talker.Type.Shout || string.IsNullOrWhiteSpace(text))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ArrivalTextDetector.IsPlayerArrivedShout:24", LogSeconds,
                    $"ArrivalTextDetector.IsPlayerArrivedShout: returns false (line 24) - inputs (type={type}, " +
                    $"text={text})");
            }

            return false;
        }

        string expected = text;
        try
        {
            if (Localization.instance != null)
            {
                string localized = Localization.instance.Localize(ArrivalToken);
                if (!string.IsNullOrWhiteSpace(localized))
                {
                    expected = localized;
                }
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ChatRelayPatches.36: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        {
            bool equals = string.Equals(text.Trim(), expected.Trim(), StringComparison.Ordinal);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ArrivalTextDetector.IsPlayerArrivedShout:40", LogSeconds,
                    $"ArrivalTextDetector.IsPlayerArrivedShout: returns {equals} (line 40)");
            }

            return equals;
        }
    }
}

/// <summary>
///     Relays locally-sent chat messages to the server. Valheim's own arrival shout ("I have arrived!") is handled
///     according to [Player Notifications] Server - Enabled: ON - it is intercepted and dropped here, never sent to
///     Discord. The server posts its own join message instead. OFF - it is relayed like any other shout, through the
///     normal chat webhook.
/// </summary>
[HarmonyPatch(typeof(Chat), "SendText")]
internal static class ChatSendTextPatch
{
    private const double LogSeconds = 2d;

    /// <summary>
    ///     Forwards a locally-sent chat message to the server via RPC.
    /// </summary>
    /// <param name="type">The chat message's talker type.</param>
    /// <param name="text">The chat message text.</param>
    internal static void Prefix(Talker.Type type, string text)
    {
        try
        {
            ZNet znet = ZNet.instance;
            bool relay = znet != null && IsRelayed(type, text);
            if (relay && znet.IsServer())
            {
                // A world hosted from Valheim's own menu: this game is the server, so there is no server peer to send
                // an RPC to (and the host is not in the peer list). Hand the message straight to the relay.
                ServerRelay.RelayHostChat(type, text);
            }

            if (relay && !znet.IsServer())
            {
                SendToServer(znet.GetServerPeer(), type, text);
            }
        }
        catch (Exception ex)
        {
            RuleLog.Verbose($"ChatSendTextPatch.Prefix: caught {ex.GetType().FullName}: {ex.Message}");
            RelayDiagnostics.Error("Could not relay chat message.", ex);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ChatSendTextPatch.Prefix", LogSeconds,
                $"ChatSendTextPatch.Prefix: type={type}, {text?.Length ?? 0} character(s)");
        }
    }

    /// <summary>
    ///     Expected outcome: true for a chat line the settings relay. Valheim's own arrival shout is ignored with
    ///     Player Notifications on (the server announces the join itself); with it off it is relayed as a normal shout.
    /// </summary>
    private static bool IsRelayed(Talker.Type type, string text)
    {
        bool wanted = !ValheimDiscordRelayPlugin.SuppressChatRelay && ClientConfig.ChatOn &&
                      RelayProtocol.IsRelayedType(type) && !string.IsNullOrEmpty(text);
        bool arrival = wanted && PlayerNotificationConfig.On && ArrivalTextDetector.IsPlayerArrivedShout(type, text);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ChatSendTextPatch.IsRelayed", LogSeconds,
                $"ChatSendTextPatch.IsRelayed: type={type}: wanted={wanted}, arrival={arrival}");
        }

        return wanted && !arrival;
    }

    private static void SendToServer(ZNetPeer serverPeer, Talker.Type type, string text)
    {
        bool canSend = serverPeer != null && ZRoutedRpc.instance != null;
        if (canSend)
        {
            int max = ClientConfig.ChatMaxMessageLength.Value;
            var package = new ZPackage();
            package.Write(RelayProtocol.ProtocolVersion);
            package.Write((int)type);
            package.Write(text.Length > max ? text.Substring(0, max) : text);
            ZRoutedRpc.instance.InvokeRoutedRPC(serverPeer.m_uid, RelayProtocol.RpcName, package);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ChatSendTextPatch.SendToServer", LogSeconds,
                $"ChatSendTextPatch.SendToServer: type={type}, sent={canSend}");
        }
    }
}
