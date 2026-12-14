// ServerRelay.cs - Server-side relay orchestration: RPC registration, chat relay and lifecycle ...

using System;
using System.Diagnostics.CodeAnalysis;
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
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3994",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S2223:Non-constant static fields should not be visible",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1067:Expressions should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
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
    internal static string _restartMarkerPath;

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
        if (ZNet.instance == null || !ZNet.instance.IsServer())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.RegisterRpc:89", Number2,
                    $"ServerRelay.RegisterRpc: returns (line 89) - when ZNet.instance == null || " +
                    $"!ZNet.instance.IsServer(): ZNet.instance={ZNet.instance}");
            }

            return;
        }

        if (_worker == null && (ServerConfig.ChatOn ||
                                ServerConfig.ServerNotificationsOn ||
                                BossConfig.On ||
                                PlayerNotificationConfig.On ||
                                ReportConfig.On))
        {
            _worker = new WebhookWorker();
            _worker.Start();
            _serverActive = true;
        }

        if (ZRoutedRpc.instance == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.RegisterRpc:103", Number2,
                    $"ServerRelay.RegisterRpc: returns (line 103) - when ZRoutedRpc.instance == null: " +
                    $"ZRoutedRpc.instance={ZRoutedRpc.instance}");
            }

            return;
        }

        if (_registeredRpc == ZRoutedRpc.instance)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.RegisterRpc:106", Number2,
                    $"ServerRelay.RegisterRpc: returns (line 106) - when _registeredRpc == ZRoutedRpc.instance: " +
                    $"_registeredRpc={_registeredRpc}, ZRoutedRpc.instance={ZRoutedRpc.instance}");
            }

            return;
        }

        ZRoutedRpc.instance.Register(RelayProtocol.RpcName, new Action<long, ZPackage>(OnClientChat));
        RelayDiagnostics.Info("Registered RPC " + RelayProtocol.RpcName);
        BossAnnouncer.Register(ZRoutedRpc.instance);
        ReportRpc.Register(ZRoutedRpc.instance);

        _registeredRpc = ZRoutedRpc.instance;
    }

    /// <summary>
    ///     Queues a ready-made webhook JSON payload (used for embeds such as boss deaths, and for messages that carry
    ///     their own avatar such as the player join/leave notifications).
    /// </summary>
    /// <param name="webhookUrl">The Discord webhook URL to post to.</param>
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
    internal static bool EnqueueJson(string webhookUrl, string payloadJson, string label,
        Action<bool> onComplete = null, bool exemptFromLimit = false)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.EnqueueJson", Number2,
                $"ServerRelay.EnqueueJson(webhookUrl={webhookUrl}, payloadJson={payloadJson}, label={label}, " +
                $"onComplete={onComplete}, exemptFromLimit={exemptFromLimit})");
        }

        WebhookWorker worker = _worker;
        if (worker == null || !_serverActive)
        {
            RelayDiagnostics.Warning("Webhook worker is not running; " + label + " was not sent.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ServerRelay.EnqueueJson:141", Number2,
                        $"ServerRelay.EnqueueJson: returns false (line 141) - inputs (webhookUrl={webhookUrl}, " +
                        $"payloadJson={payloadJson}, label={label}, onComplete={onComplete}, " +
                        $"exemptFromLimit={exemptFromLimit})");
                }

                return false;
            }
        }

        {
            bool enqueueJson = worker.EnqueueJson(webhookUrl, payloadJson, label, onComplete, exemptFromLimit);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.EnqueueJson:144", Number2,
                    $"ServerRelay.EnqueueJson: returns {enqueueJson} (line 144)");
            }

            return enqueueJson;
        }
    }

    private static void OnClientChat(long sender, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ServerRelay.OnClientChat(sender={sender}, package={package})");
        }

        if (!ServerConfig.ChatOn)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"ServerRelay.OnClientChat: returns (line 151) - inputs (sender={sender}, package={package})");
            }

            return;
        }

        try
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ServerRelay.OnClientChat: returns (line 156) - inputs (sender={sender}, package={package})");
                }

                return;
            }

            ZNetPeer peer = ZNet.instance.GetPeer(sender);
            if (peer == null)
            {
                RelayDiagnostics.Warning("Rejected chat relay from unknown peer " + sender + ".");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ServerRelay.OnClientChat: returns (line 162) - inputs (sender={sender}, " +
                            $"package={package})");
                    }

                    return;
                }
            }

            // One player cannot flood the queue and push everybody else's messages out of it.
            if (!ChatRateLimiter.Allow(sender, peer.m_playerName))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ServerRelay.OnClientChat: returns (line 167) - inputs (sender={sender}, package={package})");
                }

                return;
            }

            int version = package.ReadInt();
            if (version != RelayProtocol.ProtocolVersion)
            {
                RelayDiagnostics.Warning("Rejected chat relay from " + sender + ": unsupported protocol " + version +
                                         ".");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ServerRelay.OnClientChat: returns (line 173) - inputs (sender={sender}, " +
                            $"package={package})");
                    }

                    return;
                }
            }

            int rawType = package.ReadInt();
            if (rawType != (int)Talker.Type.Normal && rawType != (int)Talker.Type.Shout)
            {
                RelayDiagnostics.Warning("Rejected chat relay from " + sender + ": unsupported Talker.Type " + rawType +
                                         ".");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ServerRelay.OnClientChat: returns (line 180) - inputs (sender={sender}, " +
                            $"package={package})");
                    }

                    return;
                }
            }

            string text = RelayProtocol.ReadSafeString(package, RelayProtocol.MaxTextChars);
            if (string.IsNullOrWhiteSpace(text))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ServerRelay.OnClientChat: returns (line 185) - inputs (sender={sender}, package={package})");
                }

                return;
            }

            string playerName = peer.m_playerName;
            string platformId = GetPlatformId(peer);

            QueueChat((Talker.Type)rawType, text, playerName, platformId);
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

    /// <summary>
    ///     Relays a chat message typed by the local player when this game IS the server (a world hosted from Valheim's
    ///     own menu). There is no server peer to send an RPC to in that case, and the host is not in the peer list, so
    ///     ChatSendTextPatch hands the message here directly instead.
    /// </summary>
    /// <param name="type">The chat message's talker type.</param>
    /// <param name="text">The chat message text.</param>
    internal static void RelayHostChat(Talker.Type type, string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerRelay.RelayHostChat", Number2, $"ServerRelay.RelayHostChat(type={type}, text={text})");
        }

        if (!ServerConfig.ChatOn)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerRelay.RelayHostChat:210", Number2,
                    $"ServerRelay.RelayHostChat: returns (line 210) - inputs (type={type}, text={text})");
            }

            return;
        }

        try
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ServerRelay.RelayHostChat:215", Number2,
                        $"ServerRelay.RelayHostChat: returns (line 215) - inputs (type={type}, text={text})");
                }

                return;
            }

            if (type != Talker.Type.Normal && type != Talker.Type.Shout)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ServerRelay.RelayHostChat:218", Number2,
                        $"ServerRelay.RelayHostChat: returns (line 218) - inputs (type={type}, text={text})");
                }

                return;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ServerRelay.RelayHostChat:221", Number2,
                        $"ServerRelay.RelayHostChat: returns (line 221) - inputs (type={type}, text={text})");
                }

                return;
            }

            string playerName = null;
            if (Player.m_localPlayer != null)
            {
                playerName = Player.m_localPlayer.GetPlayerName();
            }

            // The host has no network peer, so there is no platform ID to read; "host" is used for the [xxxx] suffix /
            // duplicate-name numbering.
            QueueChat(type, text, playerName, "host");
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
}
