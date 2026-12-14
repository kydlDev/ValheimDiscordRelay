// PlayerNotifications.cs - Watches who is connected to this server and posts the join / leave messages to the ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Features.PlayerNotifications.Infrastructure;

/// <summary>
///     Watches who is connected to this server and posts the join / leave messages to the [Player Notifications]
///     webhook. Why this is based on connections and not on Valheim's own chat message: the game sends "I have
///     arrived!" every time a character spawns (after logging in AND after every respawn) and sends nothing at all when
///     somebody leaves. Watching the connected peers gives exactly one join per connection and one leave per
///     disconnect. Valheim's own arrival shout is still intercepted on the client (see ChatSendTextPatch) so it never
///     reaches Discord while this feature is on. Everything here runs on the main thread, from the plugin Update().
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
internal static class PlayerNotifications
{
    private const double Number2 = 2d;

    private const float PollIntervalSeconds = 1f;
    private const int MaxNameChars = 64;

    private static readonly Dictionary<long, OnlinePlayer> Online = new();

    /// <summary>
    ///     The ZNet the Online table belongs to. A new ZNet (new world session) starts from an empty table.
    /// </summary>
    private static ZNet _znet;

    /// <summary>
    ///     Set while the server / hosted world is being shut down, so everybody vanishing is not announced as leaving.
    /// </summary>
    private static bool _shuttingDown;

    /// <summary>True once the host of a game-hosted world (who is not a network peer) has spawned.</summary>
    private static bool _hostOnline;

    private static string _hostName;

    private static float _nextPollTime;
    private static bool _warnedNoWebhook;

    /// <summary>
    ///     Number of players currently online, including the host of a game-hosted world.
    /// </summary>
    internal static int Population => Online.Count + (_hostOnline ? 1 : 0);

    // ---------------------------------------------------------------- called by the plugin / patches

    /// <summary>
    ///     Polls the connected peers about once per second and announces joins and leaves.
    /// </summary>
    internal static void Tick()
    {
        try
        {
            ZNet znet = ZNet.instance;
            if (znet == null || !znet.IsServer())
            {
                Reset();
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("OnlinePlayer.Tick:63", Number2,
                            $"OnlinePlayer.Tick: returns (line 63) - when znet == null || !znet.IsServer(): " +
                            $"znet={znet}");
                    }

                    return;
                }
            }

            float now = Time.unscaledTime;
            if (now < _nextPollTime)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("OnlinePlayer.Tick:68", Number2,
                        $"OnlinePlayer.Tick: returns (line 68) - when now < _nextPollTime: now={now}, " +
                        $"_nextPollTime={_nextPollTime}");
                }

                return;
            }

            _nextPollTime = now + PollIntervalSeconds;

            if (!ReferenceEquals(znet, _znet))
            {
                Reset();
                _znet = znet;
            }

            if (_shuttingDown)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("OnlinePlayer.Tick:79", Number2,
                        $"OnlinePlayer.Tick: returns (line 79) - when _shuttingDown: _shuttingDown={_shuttingDown}");
                }

                return;
            }

            Poll(znet);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"PlayerNotifications.82: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[PlayerNotifications] Presence update failed.", ex);
        }
    }

    /// <summary>
    ///     Called the moment the game drops a connected peer (ZNet.Disconnect): a player choosing Log Out, quitting to
    ///     desktop, losing the connection or being kicked. Announces the leave straight away instead of waiting for the
    ///     next poll; the poll in Tick() stays as a fallback and cannot announce the same player twice, because the
    ///     player is removed from the Online table here first.
    /// </summary>
    /// <param name="peer">The peer that is being disconnected.</param>
    internal static void OnPeerDisconnected(ZNetPeer peer)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("OnlinePlayer.OnPeerDisconnected", Number2, $"OnlinePlayer.OnPeerDisconnected(peer={peer})");
        }

        try
        {
            ZNet znet = ZNet.instance;
            if (peer == null || znet == null || !znet.IsServer())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("OnlinePlayer.OnPeerDisconnected:103", Number2,
                        $"OnlinePlayer.OnPeerDisconnected: returns (line 103) - inputs (peer={peer})");
                }

                return;
            }

            // Everybody vanishing because the world is closing is not a wave of players leaving.
            if (_shuttingDown || !ReferenceEquals(znet, _znet))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("OnlinePlayer.OnPeerDisconnected:107", Number2,
                        $"OnlinePlayer.OnPeerDisconnected: returns (line 107) - inputs (peer={peer})");
                }

                return;
            }

            OnlinePlayer player;
            if (!Online.TryGetValue(peer.m_uid, out player))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("OnlinePlayer.OnPeerDisconnected:111", Number2,
                        $"OnlinePlayer.OnPeerDisconnected: returns (line 111) - inputs (peer={peer})");
                }

                return;
            }

            Online.Remove(peer.m_uid);
            AnnounceLeave(player.Name);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"PlayerNotifications.116: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[PlayerNotifications] Disconnect handling failed.", ex);
        }
    }

    /// <summary>
    ///     Called when the server (or a hosted world) starts shutting down: from now on peers disappearing is not a
    ///     "leave".
    /// </summary>
    internal static void MarkShuttingDown()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("OnlinePlayer.MarkShuttingDown", Number2,
                $"OnlinePlayer.MarkShuttingDown: _shuttingDown={_shuttingDown}");
        }

        _shuttingDown = true;
    }

    /// <summary>
    ///     Names of everybody currently online (peers, plus the host of a game-hosted world).
    /// </summary>
    internal static List<string> GetOnlineNames()
    {
        var names = new List<string>(Online.Count + 1);

        foreach (OnlinePlayer player in Online.Values)
        {
            names.Add(player.Name);
        }

        if (_hostOnline && _hostName != null)
        {
            names.Add(_hostName);
        }

        {
            List<string> getOnlineNames = names;
            if (RuleLog.IsOn())
            {
                ModLog.Every("OnlinePlayer.GetOnlineNames:145", Number2,
                    $"OnlinePlayer.GetOnlineNames: returns {getOnlineNames} (line 145)");
            }

            return getOnlineNames;
        }
    }

    // ---------------------------------------------------------------- message text (the exact wording lives here)

    /// <summary>
    ///     "{Player.name} has joined the world. Population: {players.count}. Good luck!"
    /// </summary>
    internal static string BuildJoinMessage(string playerName, int population)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("OnlinePlayer.BuildJoinMessage", Number2,
                $"OnlinePlayer.BuildJoinMessage(playerName={playerName}, population={population})");
        }

        return BossCatalog.EscapeDiscordMarkdown(playerName) +
               " has joined the world. Population: " +
               population.ToString(CultureInfo.InvariantCulture) +
               ". Good luck!";
    }

    /// <summary>
    ///     "{Player.name} had to leave us. Hope they had fun. Population: {players.count}."
    /// </summary>
    internal static string BuildLeaveMessage(string playerName, int population)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("OnlinePlayer.BuildLeaveMessage", Number2,
                $"OnlinePlayer.BuildLeaveMessage(playerName={playerName}, population={population})");
        }

        return BossCatalog.EscapeDiscordMarkdown(playerName) +
               " had to leave us. Hope they had fun. Population: " +
               population.ToString(CultureInfo.InvariantCulture) +
               ".";
    }

    // ---------------------------------------------------------------- internals

    private static void Reset()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("OnlinePlayer.Reset", Number2,
                $"OnlinePlayer.Reset: _znet={_znet}, _shuttingDown={_shuttingDown}");
        }

        if (Online.Count > 0)
        {
            Online.Clear();
        }

        _znet = null;
        _shuttingDown = false;
        _hostOnline = false;
        _hostName = null;
    }

    private static void Poll(ZNet znet)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("OnlinePlayer.Poll", Number2, $"OnlinePlayer.Poll(znet={znet})");
        }

        var connected = new HashSet<long>();
        var arrived = new List<OnlinePlayer>();

        foreach (ZNetPeer peer in znet.GetPeers())
        {
            // A peer that is still handshaking has no uid / name yet; it is picked up on a later poll.
            if (peer == null || peer.m_uid == 0L)
            {
                continue;
            }

            string name = CleanName(peer.m_playerName);
            if (name == null)
            {
                continue;
            }

            connected.Add(peer.m_uid);

            if (!Online.ContainsKey(peer.m_uid))
            {
                arrived.Add(new OnlinePlayer { Uid = peer.m_uid, Name = name });
            }
        }

        List<OnlinePlayer> departed = null;
        foreach (KeyValuePair<long, OnlinePlayer> pair in Online)
        {
            if (connected.Contains(pair.Key))
            {
                continue;
            }

            if (departed == null)
            {
                departed = new List<OnlinePlayer>();
            }

            departed.Add(pair.Value);
        }

        // Leaves first, so the population shown in each message follows the real order of events.
        if (departed != null)
        {
            foreach (OnlinePlayer player in departed)
            {
                Online.Remove(player.Uid);
                AnnounceLeave(player.Name);
            }
        }

        foreach (OnlinePlayer player in arrived)
        {
            Online[player.Uid] = player;
            AnnounceJoin(player.Name);
        }

        // A world hosted from Valheim's own menu: the host is not a network peer, so they are noticed through their own
        // character instead. They count towards the population but their "leave" is the server going down.
        if (!_hostOnline && !znet.IsDedicated() && Player.m_localPlayer != null)
        {
            string hostName = CleanName(Player.m_localPlayer.GetPlayerName());
            if (hostName != null)
            {
                _hostOnline = true;
                _hostName = hostName;
                AnnounceJoin(hostName);
            }
        }
    }

    private static void AnnounceJoin(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("OnlinePlayer.AnnounceJoin", Number2, $"OnlinePlayer.AnnounceJoin(name={name})");
        }

        int population = Population;

        RelayDiagnostics.Info("[PlayerNotifications] '" + name + "' joined. Population: " + population + ".");

        // Counted for the weekly report whether or not the Discord messages are enabled.
        ReportStats.RecordJoin(name);

        Send(BuildJoinMessage(name, population), true, "player joined (" + name + ")");
    }

    private static void AnnounceLeave(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("OnlinePlayer.AnnounceLeave", Number2, $"OnlinePlayer.AnnounceLeave(name={name})");
        }

        int population = Population;

        RelayDiagnostics.Info("[PlayerNotifications] '" + name + "' left. Population: " + population + ".");

        Send(BuildLeaveMessage(name, population), false, "player left (" + name + ")");
    }

    private static void Send(string content, bool arrival, string label)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("OnlinePlayer.Send", Number2,
                $"OnlinePlayer.Send(content={content}, arrival={arrival}, label={label})");
        }

        if (!PlayerNotificationConfig.On)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("OnlinePlayer.Send:287", Number2,
                    $"OnlinePlayer.Send: returns (line 287) - inputs (content={content}, arrival={arrival}, " +
                    $"label={label})");
            }

            return;
        }

        string url = PlayerNotificationConfig.WebhookUrl.Value == null
            ? string.Empty
            : PlayerNotificationConfig.WebhookUrl.Value.Trim();

        if (url.Length == 0)
        {
            if (!_warnedNoWebhook)
            {
                _warnedNoWebhook = true;
                RelayDiagnostics.Warning(
                    "[PlayerNotifications] Enabled, but [Player Notifications] Server - Webhook URL is empty; " +
                    "join/leave messages are not sent.");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("OnlinePlayer.Send:301", Number2,
                        $"OnlinePlayer.Send: returns (line 301) - inputs (content={content}, arrival={arrival}, " +
                        $"label={label})");
                }

                return;
            }
        }

        _warnedNoWebhook = false;

        string json = DiscordFormatting.BuildWebhookJson(
            PlayerNotificationConfig.WebhookName,
            content,
            PlayerNotificationConfig.GetAvatarUrl(arrival));

        ServerRelay.EnqueueJson(url, json, label);
    }

    private static string CleanName(string raw)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("OnlinePlayer.CleanName", Number2, $"OnlinePlayer.CleanName(raw={raw})");
        }

        string name = BossCatalog.StripTags(raw);
        if (name.Length == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("OnlinePlayer.CleanName:319", Number2,
                    $"OnlinePlayer.CleanName: returns null (line 319) - inputs (raw={raw})");
            }

            return null;
        }

        if (name.Length > MaxNameChars)
        {
            name = name.Substring(0, MaxNameChars);
        }

        {
            string cleanName = name;
            if (RuleLog.IsOn())
            {
                ModLog.Every("OnlinePlayer.CleanName:324", Number2,
                    $"OnlinePlayer.CleanName: returns {cleanName} (line 324)");
            }

            return cleanName;
        }
    }

    private sealed class OnlinePlayer
    {
        internal string Name;
        internal long Uid;
    }
}
