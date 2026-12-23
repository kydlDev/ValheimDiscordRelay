// ServerRelay.Part2.cs - more members of ServerRelay (class split: no class over 500 lines)

using System;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Chat.Infrastructure;

namespace ValheimDiscordRelay.Shared.Server;

internal static partial class ServerRelay
{
    private const double LogSeconds = 2d;

    /// <summary>
    ///     Builds the Discord message for one chat line and queues it on the webhook worker. Shared by the RPC path
    ///     (other players) and the host path (the local player on a game-hosted world).
    /// </summary>
    private static void QueueChat(Talker.Type type, string text, string playerName, string platformId)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.QueueChat", LogSeconds,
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
            ? GetWebhook(ServerConfig.ShoutWebhookUrl.Value)
            : GetWebhook(ServerConfig.NormalWebhookUrl.Value);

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
            ModLog.Every("ServerRelay.NotifyServerLifecycle", LogSeconds,
                $"ServerRelay.NotifyServerLifecycle(eventName={eventName})");
        }

        string url = ServerConfig.ServerNotificationsOn && _worker != null && _serverActive
            ? ServerConfig.ServerNotificationsWebhookUrl.Value
            : null;

        if (!string.IsNullOrWhiteSpace(url))
        {
            // The server name is always bold (markdown characters inside the name are escaped so they cannot break the
            // bold).
            string boldName = ServerIdentity.BoldServerName(ServerIdentity.GetServerDisplayName());
            string message = LifecycleMessage(eventName, boldName);

            if (message != null)
            {
                QueueLifecycle(url, message, eventName);
            }
        }
    }

    /// <summary>The notice for the event, or null when that notification is turned off.</summary>
    private static string LifecycleMessage(string eventName, string boldName)
    {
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

        string notice = enabled ? message : null;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.LifecycleMessage", LogSeconds,
                $"ServerRelay.LifecycleMessage: returns {notice} (line 127) - eventName={eventName}");
        }

        return notice;
    }

    private static void QueueLifecycle(string webhook, string message, string eventName)
    {
        // null username = Discord uses the name set on the webhook itself.
        string username = ServerConfig.UseDiscordWebhookName.Value
            ? null
            : ServerConfig.ServerNotificationsWebhookName;

        _worker.EnqueueJson(
            webhook,
            DiscordFormatting.BuildWebhookJson(username, message),
            "server notification (" + eventName + ")");

        if (eventName == "down" && !_worker.WaitUntilIdle(ShutdownFlushTimeoutMs))
        {
            RelayDiagnostics.Warning("Discord did not take all queued messages within " + ShutdownFlushTimeoutMs +
                                     " ms of the shutdown notice; they are retried while the plugin shuts down.");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.QueueLifecycle", LogSeconds,
                $"ServerRelay.QueueLifecycle: eventName={eventName}, message={message}");
        }
    }

    internal static string GetPlatformId(ZNetPeer peer)
    {
        string platformId = null;

        try
        {
            string hostName = peer != null && peer.m_socket != null ? peer.m_socket.GetHostName() : null;
            if (!string.IsNullOrWhiteSpace(hostName))
            {
                platformId = hostName.Trim();
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ServerRelay.183: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        if (platformId == null)
        {
            platformId = peer != null ? peer.m_uid.ToString() : "unknown";
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.GetPlatformId", LogSeconds,
                $"ServerRelay.GetPlatformId: returns {platformId} (line 192) - peer={peer}");
        }

        return platformId;
    }

    private static string GetWebhook(string specificWebhook)
    {
        string webhook;
        if (!string.IsNullOrWhiteSpace(specificWebhook))
        {
            webhook = specificWebhook.Trim();
        }
        else
        {
            webhook = ServerConfig.WebhookUrl.Value != null ? ServerConfig.WebhookUrl.Value.Trim() : string.Empty;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.GetWebhook", LogSeconds,
                $"ServerRelay.GetWebhook: webhook set={webhook.Length > 0}");
        }

        return webhook;
    }
}
