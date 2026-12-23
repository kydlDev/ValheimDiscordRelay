// ServerRelay.cs - Server-side relay orchestration: RPC registration, chat relay and lifecycle ...

using System;
using System.IO;
using BepInEx;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Features.Chat.Domain;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Shared.Server;

/// <summary>
///     Server-side relay orchestration: RPC registration, chat relay and lifecycle notifications. (Join/leave messages
///     are in PlayerNotifications, the weekly report in the Report folder.)
/// </summary>
internal static partial class ServerRelay
{
    /// <summary>
    ///     The longest the game's main thread waits, at server shutdown, for the queued messages (including the "going
    ///     down" notice) to reach Discord (see NotifyServerLifecycle). Startup never waits.
    /// </summary>
    private const int ShutdownFlushTimeoutMs = 2000;

    /// <summary>
    ///     The longest the plugin's teardown keeps sending what is still queued before the process ends (see Shutdown).
    /// </summary>
    private const int ShutdownDrainTimeoutMs = 4000;

    private static ZRoutedRpc _registeredRpc;
    private static WebhookWorker _worker;
    private static bool _serverActive;
    internal static string _restartMarkerPath { get; set; }

    /// <summary>
    ///     True once the webhook worker is running, i.e. messages can be queued.
    /// </summary>
    internal static bool IsActive => _worker != null && _serverActive;

    /// <summary>
    ///     Called once from the plugin Awake(), after ModSettings.Bind().
    /// </summary>
    internal static void Initialize()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ServerRelay.Initialize: _restartMarkerPath={_restartMarkerPath}");
        }

        _restartMarkerPath = Path.Combine(Paths.CachePath, "ValheimDiscordRelay.clean-shutdown");

        ServerConfig.Enabled.SettingChanged += OnRelaySettingChanged;
        ServerConfig.ServerNotificationsEnabled.SettingChanged += OnRelaySettingChanged;
        BossConfig.Enabled.SettingChanged += OnRelaySettingChanged;
        PlayerNotificationConfig.Enabled.SettingChanged += OnRelaySettingChanged;
        ReportConfig.Enabled.SettingChanged += OnRelaySettingChanged;
        ModSettings.EnableMod.SettingChanged += OnRelaySettingChanged;
    }

    /// <summary>
    ///     Called once from the plugin OnDestroy().
    /// </summary>
    internal static void Shutdown()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ServerRelay.Shutdown: _worker={_worker}, _registeredRpc={_registeredRpc}");
        }

        if (ServerConfig.Enabled != null)
        {
            ServerConfig.Enabled.SettingChanged -= OnRelaySettingChanged;
        }

        if (ServerConfig.ServerNotificationsEnabled != null)
        {
            ServerConfig.ServerNotificationsEnabled.SettingChanged -= OnRelaySettingChanged;
        }

        if (BossConfig.Enabled != null)
        {
            BossConfig.Enabled.SettingChanged -= OnRelaySettingChanged;
        }

        if (PlayerNotificationConfig.Enabled != null)
        {
            PlayerNotificationConfig.Enabled.SettingChanged -= OnRelaySettingChanged;
        }

        if (ReportConfig.Enabled != null)
        {
            ReportConfig.Enabled.SettingChanged -= OnRelaySettingChanged;
        }

        if (ModSettings.EnableMod != null)
        {
            ModSettings.EnableMod.SettingChanged -= OnRelaySettingChanged;
        }

        // Send what is still queued (bounded) instead of throwing it away: the process is about to end.
        WebhookWorker worker = _worker;
        if (worker != null)
        {
            worker.Stop(ShutdownDrainTimeoutMs);
        }

        _worker = null;
        _registeredRpc = null;
        _serverActive = false;
        ChatRateLimiter.Reset();
    }

    private static void OnRelaySettingChanged(object sender, EventArgs args)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ServerRelay.OnRelaySettingChanged(sender={sender}, args={args})");
        }

        RegisterRpc();
    }

    internal static void RegisterRpc()
    {
        bool server = ZNet.instance != null && ZNet.instance.IsServer();

        if (server)
        {
            StartWorkerIfWanted();
            RegisterRpcHandlers();
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.RegisterRpc", LogSeconds,
                $"ServerRelay.RegisterRpc: server={server}, worker={_worker}, registered={_registeredRpc}");
        }
    }

    private static void StartWorkerIfWanted()
    {
        bool wanted = _worker == null && AnyRelayOn();

        if (wanted)
        {
            _worker = new WebhookWorker();
            _worker.Start();
            _serverActive = true;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.StartWorkerIfWanted", LogSeconds,
                $"ServerRelay.StartWorkerIfWanted: wanted={wanted}, serverActive={_serverActive}");
        }
    }

    /// <summary>True when any feature that posts to Discord from the server is switched on.</summary>
    private static bool AnyRelayOn()
    {
        bool chatOrNotifications = ServerConfig.ChatOn || ServerConfig.ServerNotificationsOn;
        bool bossOrPlayers = BossConfig.On || PlayerNotificationConfig.On;
        bool anyOn = chatOrNotifications || bossOrPlayers || ReportConfig.On;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.AnyRelayOn", LogSeconds, $"ServerRelay.AnyRelayOn: returns {anyOn} (line 140)");
        }

        return anyOn;
    }

    private static void RegisterRpcHandlers()
    {
        ZRoutedRpc rpc = ZRoutedRpc.instance;
        bool register = rpc != null && _registeredRpc != rpc;

        if (register)
        {
            rpc.Register(RelayProtocol.RpcName, new Action<long, ZPackage>(OnClientChat));
            RelayDiagnostics.Info("Registered RPC " + RelayProtocol.RpcName);
            BossAnnouncer.Register(rpc);
            ReportRpc.Register(rpc);

            _registeredRpc = rpc;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.RegisterRpcHandlers", LogSeconds,
                $"ServerRelay.RegisterRpcHandlers: register={register}, rpc={rpc}");
        }
    }

    /// <summary>
    ///     Queues a ready-made webhook JSON payload (used for embeds such as boss deaths, and for messages that carry
    ///     their own avatar such as the player join/leave notifications).
    /// </summary>
    /// <param name="webhook">The Discord webhook address to post to.</param>
    /// <param name="payloadJson">The complete JSON body.</param>
    /// <param name="label">Short description for log lines.</param>
    /// <param name="onComplete">
    ///     Optional. Called once with true when Discord accepted the payload, false when it could not be delivered (on
    ///     another thread).
    /// </param>
    /// <param name="exemptFromLimit">
    ///     True for a message the queue limit must not drop (the weekly report's parts); see WebhookWorker.EnqueueJson.
    /// </param>
    /// <returns>True if the payload was queued; false if the worker is not running or no webhook was given.</returns>
    internal static bool EnqueueJson(string webhook, string payloadJson, string label,
        Action<bool> onComplete = null, bool exemptFromLimit = false)
    {
        WebhookWorker worker = _worker;
        bool queued = false;

        if (worker == null || !_serverActive)
        {
            RelayDiagnostics.Warning("Webhook worker is not running; " + label + " was not sent.");
        }
        else
        {
            queued = worker.EnqueueJson(webhook, payloadJson, label, onComplete, exemptFromLimit);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.EnqueueJson", LogSeconds,
                $"ServerRelay.EnqueueJson: returns {queued} (line 144) - label={label}, " +
                $"exemptFromLimit={exemptFromLimit}");
        }

        return queued;
    }

    private static void OnClientChat(long sender, ZPackage package)
    {
        bool chatOn = ServerConfig.ChatOn;

        if (chatOn)
        {
            try
            {
                ReadClientChat(sender, package);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ServerRelay.191: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("Failed to process incoming chat relay.", ex);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ServerRelay.OnClientChat: sender={sender}, chatOn={chatOn}");
        }
    }

    private static void ReadClientChat(long sender, ZPackage package)
    {
        ZNetPeer peer = ZNet.instance != null && ZNet.instance.IsServer() ? ZNet.instance.GetPeer(sender) : null;
        bool server = ZNet.instance != null && ZNet.instance.IsServer();

        if (server && peer == null)
        {
            RelayDiagnostics.Warning("Rejected chat relay from unknown peer " + sender + ".");
        }
        else if (peer != null &&
                 ChatRateLimiter.Allow(sender, peer.m_playerName, KyClock.UtcNow, RelayDiagnostics.Warning))
        {
            // One player cannot flood the queue and push everybody else's messages out of it.
            ReadChatPackage(sender, package, peer);
        }
        else
        {
            // not the server, or the player sends too fast (the limiter wrote that): nothing to relay
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ServerRelay.ReadClientChat: sender={sender}, server={server}, peer={peer}");
        }
    }

    private static void ReadChatPackage(long sender, ZPackage package, ZNetPeer peer)
    {
        int rawType;
        string text;
        string reject = ReadChatFields(package, out rawType, out text);

        if (reject != null)
        {
            RelayDiagnostics.Warning("Rejected chat relay from " + sender + reject);
        }
        else if (!string.IsNullOrWhiteSpace(text))
        {
            QueueChat((Talker.Type)rawType, text, peer.m_playerName, GetPlatformId(peer));
        }
        else
        {
            // an empty line: nothing to relay
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ServerRelay.ReadChatPackage: sender={sender}, reject={reject}, rawType={rawType}");
        }
    }

    /// <summary>
    ///     Reads the protocol version, the talker type and the text, in that order, stopping at the first one the
    ///     server does not accept. Returns why the message was rejected, or null when it is acceptable.
    /// </summary>
    private static string ReadChatFields(ZPackage package, out int rawType, out string text)
    {
        string reject = null;
        rawType = 0;
        text = null;

        int version = package.ReadInt();
        if (version != RelayProtocol.ProtocolVersion)
        {
            reject = ": unsupported protocol " + version + ".";
        }

        if (reject == null)
        {
            rawType = package.ReadInt();
            if (rawType != (int)Talker.Type.Normal && rawType != (int)Talker.Type.Shout)
            {
                reject = ": unsupported Talker.Type " + rawType + ".";
            }
        }

        if (reject == null)
        {
            text = RelayProtocol.ReadSafeString(package, RelayProtocol.MaxTextChars);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ServerRelay.ReadChatFields: returns {reject} (line 180) - rawType={rawType}");
        }

        return reject;
    }

    /// <summary>
    ///     Relays a chat message typed by the local player when this game IS the server (a world hosted from Valheim's
    ///     own menu). There is no server peer to send an RPC to in that case, and the host is not in the peer list, so
    ///     ChatSendTextPatch hands the message here directly instead.
    /// </summary>
    /// <param name="type">The chat message's talker type.</param>
    /// <param name="text">The chat message text.</param>
    internal static void RelayHostChat(Talker.Type type, string text)
    {
        bool chatOn = ServerConfig.ChatOn;

        if (chatOn)
        {
            try
            {
                QueueHostChat(type, text);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ServerRelay.231: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("Failed to relay the host's chat message.", ex);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.RelayHostChat", LogSeconds,
                $"ServerRelay.RelayHostChat: chatOn={chatOn}, type={type}, text={text}");
        }
    }

    private static void QueueHostChat(Talker.Type type, string text)
    {
        bool server = ZNet.instance != null && ZNet.instance.IsServer();
        bool chatType = type == Talker.Type.Normal || type == Talker.Type.Shout;
        bool relay = server && chatType && !string.IsNullOrWhiteSpace(text);

        if (relay)
        {
            string playerName = Player.m_localPlayer != null ? Player.m_localPlayer.GetPlayerName() : null;

            // The host has no network peer, so there is no platform ID to read; "host" is used for the [xxxx] suffix /
            // duplicate-name numbering.
            QueueChat(type, text, playerName, "host");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.QueueHostChat", LogSeconds,
                $"ServerRelay.QueueHostChat: relay={relay}, type={type}, text={text}");
        }
    }
}
