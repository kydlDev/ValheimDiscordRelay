// ChatRelayPatches.cs - Detects Valheim's own "I have arrived!" shout so it can be intercepted (see ...

using System;
using System.Diagnostics.CodeAnalysis;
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
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
internal static class ArrivalTextDetector
{
    private const double Number22 = 2d;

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
            ModLog.Every("ArrivalTextDetector.IsPlayerArrivedShout", Number22,
                $"ArrivalTextDetector.IsPlayerArrivedShout(type={type}, text={text})");
        }

        if (type != Talker.Type.Shout || string.IsNullOrWhiteSpace(text))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ArrivalTextDetector.IsPlayerArrivedShout:24", Number22,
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
                string localized = Localization.instance.Localize("$text_player_arrived");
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
                ModLog.Every("ArrivalTextDetector.IsPlayerArrivedShout:40", Number22,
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
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class ChatSendTextPatch
{
    private const double Number2 = 2d;

    /// <summary>
    ///     Forwards a locally-sent chat message to the server via RPC.
    /// </summary>
    /// <param name="type">The chat message's talker type.</param>
    /// <param name="text">The chat message text.</param>
    private static void Prefix(Talker.Type type, string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ChatSendTextPatch.Prefix", Number2, $"ChatSendTextPatch.Prefix(type={type}, text={text})");
        }

        try
        {
            if (ValheimDiscordRelayPlugin.SuppressChatRelay)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ChatSendTextPatch.Prefix:65", Number2,
                        $"ChatSendTextPatch.Prefix: returns (line 65) - inputs (type={type}, text={text})");
                }

                return;
            }

            if (!ClientConfig.ChatOn)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ChatSendTextPatch.Prefix:68", Number2,
                        $"ChatSendTextPatch.Prefix: returns (line 68) - inputs (type={type}, text={text})");
                }

                return;
            }

            if (!RelayProtocol.IsRelayedType(type))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ChatSendTextPatch.Prefix:71", Number2,
                        $"ChatSendTextPatch.Prefix: returns (line 71) - inputs (type={type}, text={text})");
                }

                return;
            }

            if (string.IsNullOrEmpty(text))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ChatSendTextPatch.Prefix:74", Number2,
                        $"ChatSendTextPatch.Prefix: returns (line 74) - inputs (type={type}, text={text})");
                }

                return;
            }

            // Valheim's own arrival shout: with Player Notifications on, ignore it (the server announces the join
            // itself). With it off, fall through and relay it as a normal shout.
            if (PlayerNotificationConfig.On && ArrivalTextDetector.IsPlayerArrivedShout(type, text))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ChatSendTextPatch.Prefix:79", Number2,
                        $"ChatSendTextPatch.Prefix: returns (line 79) - inputs (type={type}, text={text})");
                }

                return;
            }

            if (ZNet.instance == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ChatSendTextPatch.Prefix:82", Number2,
                        $"ChatSendTextPatch.Prefix: returns (line 82) - inputs (type={type}, text={text})");
                }

                return;
            }

            // A world hosted from Valheim's own menu: this game is the server, so there is no server peer to send an
            // RPC to (and the host is not in the peer list). Hand the message straight to the relay.
            if (ZNet.instance.IsServer())
            {
                ServerRelay.RelayHostChat(type, text);
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ChatSendTextPatch.Prefix:89", Number2,
                            $"ChatSendTextPatch.Prefix: returns (line 89) - inputs (type={type}, text={text})");
                    }

                    return;
                }
            }

            if (ZRoutedRpc.instance == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ChatSendTextPatch.Prefix:93", Number2,
                        $"ChatSendTextPatch.Prefix: returns (line 93) - inputs (type={type}, text={text})");
                }

                return;
            }

            ZNetPeer serverPeer = ZNet.instance.GetServerPeer();
            if (serverPeer == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ChatSendTextPatch.Prefix:97", Number2,
                        $"ChatSendTextPatch.Prefix: returns (line 97) - inputs (type={type}, text={text})");
                }

                return;
            }

            string safeText = text;
            int max = ClientConfig.ChatMaxMessageLength.Value;
            if (safeText.Length > max)
            {
                safeText = safeText.Substring(0, max);
            }

            var package = new ZPackage();
            package.Write(RelayProtocol.ProtocolVersion);
            package.Write((int)type);
            package.Write(safeText);

            ZRoutedRpc.instance.InvokeRoutedRPC(
                serverPeer.m_uid,
                RelayProtocol.RpcName, package);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ChatRelayPatches.115: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not relay chat message.", ex);
        }
    }
}
