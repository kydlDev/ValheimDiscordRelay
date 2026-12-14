// ServerRelay.Part2.cs - more members of ServerRelay (class split: no class over 500 lines)

using System;
using System.IO;
using BepInEx;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Features.Chat.Domain;
using ValheimDiscordRelay.Features.Chat.Infrastructure;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Shared.Server;

internal static partial class ServerRelay
{
    /// <summary>
    ///     Builds the Discord message for one chat line and queues it on the webhook worker. Shared by the RPC path
    ///     (other players) and the host path (the local player on a game-hosted world).
    /// </summary>
    private static void QueueChat(Talker.Type type, string text, string playerName, string platformId)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.QueueChat", 2d,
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
            ModLog.Every("ServerRelay.NotifyServerLifecycle", 2d,
                $"ServerRelay.NotifyServerLifecycle(eventName={eventName})");
        }

        if (!ServerConfig.ServerNotificationsOn || _worker == null || !_serverActive)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.NotifyServerLifecycle:288", 2d,
                    $"ServerRelay.NotifyServerLifecycle: returns (line 288) - inputs (eventName={eventName})");
            }

            return;
        }

        string url = ServerConfig.ServerNotificationsWebhookUrl.Value;
        if (string.IsNullOrWhiteSpace(url))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.NotifyServerLifecycle:292", 2d,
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
                ModLog.Every("ServerRelay.NotifyServerLifecycle:316", 2d,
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
            ModLog.Every("ServerRelay.GetPlatformId", 2d, $"ServerRelay.GetPlatformId(peer={peer})");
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
                        ModLog.Every("ServerRelay.GetPlatformId:446", 2d,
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
                ModLog.Every("ServerRelay.GetPlatformId:453", 2d,
                    $"ServerRelay.GetPlatformId: returns {getPlatformId} (line 453)");
            }

            return getPlatformId;
        }
    }

    private static string GetWebhookUrl(string specificWebhook)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.GetWebhookUrl", 2d,
                $"ServerRelay.GetWebhookUrl(specificWebhook={specificWebhook})");
        }

        if (!string.IsNullOrWhiteSpace(specificWebhook))
        {
            string getWebhookUrl = specificWebhook.Trim();
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.GetWebhookUrl:460", 2d,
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
                ModLog.Every("ServerRelay.GetWebhookUrl:462", 2d,
                    $"ServerRelay.GetWebhookUrl: returns {getWebhookUrlResult} (line 462)");
            }

            return getWebhookUrlResult;
        }
    }
}
