// ServerRelay.Part2.cs - more members of ServerRelay (class split: no class over 500 lines)

using System;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Chat.Infrastructure;

namespace ValheimDiscordRelay.Shared.Server;

[SuppressMessage("Major Code Smell", "S3995",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1066:Mergeable \"if\" statements should be combined",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class ServerRelay
{
    private const double Number2 = 2d;

    /// <summary>
    ///     Builds the Discord message for one chat line and queues it on the webhook worker. Shared by the RPC path
    ///     (other players) and the host path (the local player on a game-hosted world).
    /// </summary>
    private static void QueueChat(Talker.Type type, string text, string playerName, string platformId)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.QueueChat", Number2,
                $"ServerRelay.QueueChat(type={type}, text={text}, playerName={playerName}, platformId={platformId})");
        }

        if (text.Length > ServerConfig.MaxMessageLength.Value)
        {
            text = text.Substring(0, ServerConfig.MaxMessageLength.Value);
        }

        if (string.IsNullOrWhiteSpace(playerName))
        {
            playerName = "Unknown Player";
        }

        string characterKey = playerName + "|" + platformId;

        var message = new RelayMessage
        {
            Type = type,
            Text = text,
            PlayerName = playerName,
            PlatformId = platformId,
            CharacterKey = characterKey
        };

        string username = RelayUsernames.BuildDiscordUsername(message);
        string content = DiscordFormatting.BuildContent(
            message,
            ServerConfig.ShoutAnsi.Value,
            ServerConfig.NormalAnsi.Value,
            ServerConfig.MaxMessageLength.Value);

        string webhookUrl = message.Type == Talker.Type.Shout
            ? GetWebhookUrl(ServerConfig.ShoutWebhookUrl.Value)
            : GetWebhookUrl(ServerConfig.NormalWebhookUrl.Value);

        if (_worker != null && _serverActive)
        {
            _worker.Enqueue(webhookUrl, username, content);
        }
    }

    /// <summary>
    ///     Queues a server Up/Restart/Down notification like every other message, so it keeps its place in line (the
    ///     "going down" notice arrives after the messages queued before it). Starting never waits for Discord. At
    ///     shutdown the queue is given a short, bounded time to empty, because the process is about to exit; a slow or
    ///     unreachable Discord therefore delays a shutdown by at most <see cref="ShutdownFlushTimeoutMs" />, and
    ///     anything still unsent is tried again for a few more seconds when the plugin is torn down (see Shutdown).
    /// </summary>
    /// <param name="eventName">One of "up", "restart" or "down".</param>
    internal static void NotifyServerLifecycle(string eventName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.NotifyServerLifecycle", Number2,
                $"ServerRelay.NotifyServerLifecycle(eventName={eventName})");
        }

        if (!ServerConfig.ServerNotificationsOn || _worker == null || !_serverActive)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.NotifyServerLifecycle:288", Number2,
                    $"ServerRelay.NotifyServerLifecycle: returns (line 288) - inputs (eventName={eventName})");
            }

            return;
        }

        string url = ServerConfig.ServerNotificationsWebhookUrl.Value;
        if (string.IsNullOrWhiteSpace(url))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.NotifyServerLifecycle:292", Number2,
                    $"ServerRelay.NotifyServerLifecycle: returns (line 292) - inputs (eventName={eventName})");
            }

            return;
        }

        // The server name is always bold (markdown characters inside the name are escaped so they cannot break the
        // bold).
        string boldName = ServerIdentity.BoldServerName(ServerIdentity.GetServerDisplayName());

        bool enabled;
        string message;
        if (eventName == "restart")
        {
            enabled = ServerConfig.ServerRestartNotification.Value;
            message = "Server " + boldName + " restarted.";
        }
        else if (eventName == "down")
        {
            enabled = ServerConfig.ServerDownNotification.Value;
            message = "Server " + boldName + " is going down.";
        }
        else
        {
            enabled = ServerConfig.ServerUpNotification.Value;
            message = "Server " + boldName + " is up.";
        }

        if (!enabled)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.NotifyServerLifecycle:316", Number2,
                    $"ServerRelay.NotifyServerLifecycle: returns (line 316) - inputs (eventName={eventName})");
            }

            return;
        }

        // null username = Discord uses the name set on the webhook itself.
        string username = ServerConfig.UseDiscordWebhookName.Value
            ? null
            : ServerConfig.ServerNotificationsWebhookName;

        _worker.EnqueueJson(
            url,
            DiscordFormatting.BuildWebhookJson(username, message),
            "server notification (" + eventName + ")");

        if (eventName == "down")
        {
            if (!_worker.WaitUntilIdle(ShutdownFlushTimeoutMs))
            {
                RelayDiagnostics.Warning("Discord did not take all queued messages within " + ShutdownFlushTimeoutMs +
                                         " ms of the shutdown notice; they are retried while the plugin shuts down.");
            }
        }
    }

    internal static string GetPlatformId(ZNetPeer peer)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.GetPlatformId", Number2, $"ServerRelay.GetPlatformId(peer={peer})");
        }

        try
        {
            if (peer != null && peer.m_socket != null)
            {
                string hostName = peer.m_socket.GetHostName();
                if (!string.IsNullOrWhiteSpace(hostName))
                {
                    string trim = hostName.Trim();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ServerRelay.GetPlatformId:446", Number2,
                            $"ServerRelay.GetPlatformId: returns {trim} (line 446)");
                    }

                    return trim;
                }
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ServerRelay.451: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        {
            string getPlatformId = peer != null ? peer.m_uid.ToString() : "unknown";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.GetPlatformId:453", Number2,
                    $"ServerRelay.GetPlatformId: returns {getPlatformId} (line 453)");
            }

            return getPlatformId;
        }
    }

    private static string GetWebhookUrl(string specificWebhook)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.GetWebhookUrl", Number2,
                $"ServerRelay.GetWebhookUrl(specificWebhook={specificWebhook})");
        }

        if (!string.IsNullOrWhiteSpace(specificWebhook))
        {
            string getWebhookUrl = specificWebhook.Trim();
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.GetWebhookUrl:460", Number2,
                    $"ServerRelay.GetWebhookUrl: returns {getWebhookUrl} (line 460)");
            }

            return getWebhookUrl;
        }

        {
            string getWebhookUrlResult = ServerConfig.WebhookUrl.Value != null
                ? ServerConfig.WebhookUrl.Value.Trim()
                : string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.GetWebhookUrl:462", Number2,
                    $"ServerRelay.GetWebhookUrl: returns {getWebhookUrlResult} (line 462)");
            }

            return getWebhookUrlResult;
        }
    }
}
