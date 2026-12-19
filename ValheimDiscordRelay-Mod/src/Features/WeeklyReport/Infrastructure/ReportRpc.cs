// ReportRpc.cs - Server side of the weekly-report RPCs: receives what the clients measured and adds it ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>
///     Server side of the weekly-report RPCs: receives what the clients measured and adds it to ReportStats. The client
///     that owns a creature measures the damage dealt to it and the kill, and the dying player reports their own death;
///     each sends it here. As with the boss damage report, the server trusts the connected game's numbers but never
///     trusts the sender to be a stranger: unknown peers, other protocol versions and absurd sizes are dropped. It also
///     answers the in-game report window: a player's game asks for a snapshot and gets the current numbers back (see
///     ReportSnapshotCodec for what is sent). That request is rate limited per player.
/// </summary>
internal static class ReportRpc
{
    private const double Number2 = 2d;

    /// <summary>
    ///     The window asks at most every 3 seconds; anything faster than this from one player is dropped.
    /// </summary>
    private const double MinSnapshotIntervalSeconds = 1.0;

    private const int MaxRememberedPeers = 128;

    private static readonly Dictionary<long, DateTimeOffset> LastSnapshotRequestUtc = new();

    internal static void Register(ZRoutedRpc rpc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportRpc.Register", Number2, $"ReportRpc.Register(rpc={rpc})");
        }

        rpc.Register<ZPackage>(ReportProtocol.ActivityRpcName, OnActivity);
        rpc.Register<ZPackage>(ReportProtocol.EventRpcName, OnEvent);
        rpc.Register<ZPackage>(ReportProtocol.SnapshotRequestRpcName, OnSnapshotRequest);
        RelayDiagnostics.Info("Registered RPC " + ReportProtocol.ActivityRpcName);
        RelayDiagnostics.Info("Registered RPC " + ReportProtocol.EventRpcName);
        RelayDiagnostics.Info("Registered RPC " + ReportProtocol.SnapshotRequestRpcName);
    }

    /// <summary>
    ///     A player's report window asks for the current numbers. The answer goes back to that player only. It is sent
    ///     even while the report or the window is switched off (with just a status), so the window can say why it has
    ///     nothing to show instead of waiting for a reply that never comes.
    /// </summary>
    private static void OnSnapshotRequest(long sender, ZPackage package)
    {
        try
        {
            HandleSnapshotRequest(sender, package);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportRpc.72: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Failed to answer a snapshot request.", ex);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.OnSnapshotRequest: sender={sender}, package={package}");
        }
    }

    private static void HandleSnapshotRequest(long sender, ZPackage package)
    {
        bool answered = false;

        if (KnownPeer(sender, "snapshot request") != null && package.ReadInt() == ReportProtocol.ProtocolVersion)
        {
            answered = AllowSnapshotRequest(sender);

            if (answered)
            {
                SendSnapshot(sender);
            }
            else
            {
                RelayDiagnostics.Debug("[Report] Dropped a snapshot request from " + sender + ": too many requests.");
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.HandleSnapshotRequest: sender={sender}, answered={answered}");
        }
    }

    private static void SendSnapshot(long sender)
    {
        var reply = new ZPackage();
        ReportSnapshotCodec.Write(reply, ReportSnapshotCodec.BuildCurrent());

        if (ZRoutedRpc.instance != null)
        {
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, ReportProtocol.SnapshotReplyRpcName, reply);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.SendSnapshot: sender={sender}, routed={ZRoutedRpc.instance != null}");
        }
    }

    /// <summary>
    ///     The connected peer of this sender, when this game is the server and knows the sender; otherwise null (and a
    ///     warning when the sender is a stranger).
    /// </summary>
    private static ZNetPeer KnownPeer(long sender, string what)
    {
        ZNetPeer peer = null;

        if (ZNet.instance != null && ZNet.instance.IsServer())
        {
            peer = ZNet.instance.GetPeer(sender);

            if (peer == null)
            {
                RelayDiagnostics.Warning("[Report] Rejected " + what + " from unknown peer " + sender + ".");
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.KnownPeer: returns {peer} (line 54) - sender={sender}, what={what}");
        }

        return peer;
    }

    /// <summary>
    ///     Tells every connected player's game that a new statistics period has started, so the games forget the
    ///     highest hits they already sent (see ReportTracker.OnPeriodReset). Server only; a game that does not know the
    ///     message (an older build) just ignores it. Players that connect later start with no memory anyway.
    /// </summary>
    internal static void BroadcastPeriodReset()
    {
        try
        {
            ZNet znet = ZNet.instance;
            ZRoutedRpc rpc = ZRoutedRpc.instance;
            if (znet == null || rpc == null || !znet.IsServer())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportRpc.BroadcastPeriodReset:91", Number2,
                        $"ReportRpc.BroadcastPeriodReset: returns (line 91) - when znet == null || rpc == null || " +
                        $"!znet.IsServer(): znet={znet}, rpc={rpc}");
                }

                return;
            }

            foreach (ZNetPeer peer in znet.GetPeers())
            {
                // A peer that is still handshaking has no uid yet; it connects with an empty memory anyway.
                if (peer == null || peer.m_uid == 0L)
                {
                    continue;
                }

                var package = new ZPackage();
                package.Write(ReportProtocol.ProtocolVersion);
                rpc.InvokeRoutedRPC(peer.m_uid, ReportProtocol.PeriodResetRpcName, package);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportRpc.104: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not tell the players that a new period started.", ex);
        }
    }

    /// <summary>
    ///     One player cannot make the server build snapshots in a loop.
    /// </summary>
    private static bool AllowSnapshotRequest(long sender)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.AllowSnapshotRequest(sender={sender})");
        }

        DateTimeOffset now = WallClock.UtcNow;

        DateTimeOffset last;
        if (LastSnapshotRequestUtc.TryGetValue(sender, out last) &&
            (now - last).TotalSeconds < MinSnapshotIntervalSeconds)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportRpc.AllowSnapshotRequest: returns false (line 120) - inputs (sender={sender})");
            }

            return false;
        }

        // Players come and go all week: start over rather than let the table grow without limit.
        if (LastSnapshotRequestUtc.Count >= MaxRememberedPeers && !LastSnapshotRequestUtc.ContainsKey(sender))
        {
            LastSnapshotRequestUtc.Clear();
        }

        LastSnapshotRequestUtc[sender] = now;
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportRpc.AllowSnapshotRequest: returns true (line 127) - inputs (sender={sender})");
            }

            return true;
        }
    }

    /// <summary>
    ///     Batched damage dealt and mob kills, one entry per player.
    /// </summary>
    private static void OnActivity(long sender, ZPackage package)
    {
        bool reportOn = ReportConfig.On;

        if (reportOn)
        {
            try
            {
                HandleActivity(sender, package);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ReportRpc.170: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("[Report] Failed to process activity report.", ex);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.OnActivity: sender={sender}, reportOn={reportOn}");
        }
    }

    private static void HandleActivity(long sender, ZPackage package)
    {
        int count = 0;

        if (KnownPeer(sender, "activity report") != null && package.ReadInt() == ReportProtocol.ProtocolVersion)
        {
            count = package.ReadInt();

            if (count < 0 || count > ReportProtocol.MaxEntriesPerMessage)
            {
                RelayDiagnostics.Warning("[Report] Rejected activity report from " + sender + ": bad entry count " +
                                         count + ".");
            }
            else
            {
                ReadActivityEntries(package, count);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.HandleActivity: sender={sender}, count={count}");
        }
    }

    private static void ReadActivityEntries(ZPackage package, int count)
    {
        for (int i = 0; i < count; i++)
        {
            string player = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            float damage = package.ReadSingle();
            int kills = package.ReadInt();

            ReportStats.RecordActivity(player, damage, kills);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.ReadActivityEntries: count={count}");
        }
    }

    /// <summary>
    ///     A single event: a player death, a boss kill, a mob kill, a highest hit, the best hit a boss received or the
    ///     best hit on a kind of mob.
    /// </summary>
    private static void OnEvent(long sender, ZPackage package)
    {
        bool reportOn = ReportConfig.On;

        if (reportOn)
        {
            try
            {
                HandleEvent(sender, package);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ReportRpc.267: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("[Report] Failed to process event report.", ex);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.OnEvent: sender={sender}, reportOn={reportOn}");
        }
    }

    private static void HandleEvent(long sender, ZPackage package)
    {
        ZNetPeer peer = KnownPeer(sender, "event report");
        bool read = peer != null && package.ReadInt() == ReportProtocol.ProtocolVersion;

        if (read)
        {
            int kind = package.ReadInt();
            string key = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            string bossName = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            string killer = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            bool carriesDamage = kind == ReportProtocol.EventHighestHit || kind == ReportProtocol.EventBossHit ||
                                 kind == ReportProtocol.EventMobHit || kind == ReportProtocol.EventDeathHit;
            float hitDamage = carriesDamage ? package.ReadSingle() : 0f;

            RecordEvent(sender, kind, peer.m_playerName, new EventText(key, bossName, killer), hitDamage);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.HandleEvent: sender={sender}, read={read}");
        }
    }

    /// <summary>The three texts every event report carries; what each one means depends on the kind of event.</summary>
    private readonly struct EventText
    {
        internal EventText(string key, string bossName, string killer)
        {
            Key = key;
            BossName = bossName;
            Killer = killer;

            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportRpc.EventText: key={key}, bossName={bossName}, killer={killer}");
            }
        }

        internal string Key { get; }

        internal string BossName { get; }

        internal string Killer { get; }
    }

    private static void RecordEvent(long sender, int kind, string peerName, EventText text, float hitDamage)
    {
        if (kind == ReportProtocol.EventPlayerDeath)
        {
            RecordDeathEvent(peerName, text);
        }
        else if (kind == ReportProtocol.EventBossKill)
        {
            ReportStats.RecordBossKill(text.Key, text.BossName, text.Killer);
        }
        else if (kind == ReportProtocol.EventMobKill)
        {
            // key is the mob's prefab name, bossName its name (English or a key, empty from an older build).
            ReportStats.RecordMobKill(text.Killer, text.Key, text.BossName);
        }
        else if (kind == ReportProtocol.EventHighestHit)
        {
            ReportStats.RecordHighestHit(HitterOf(text.Killer, peerName), hitDamage, text.Key, text.BossName);
        }
        else if (kind == ReportProtocol.EventBossHit)
        {
            // key is the boss's instance key, bossName the weapon.
            ReportStats.RecordBossHit(text.Key, HitterOf(text.Killer, peerName), hitDamage, text.BossName);
        }
        else if (kind == ReportProtocol.EventMobHit)
        {
            // key is the mob's prefab name, bossName its name (English or a key).
            ReportStats.RecordMobHit(HitterOf(text.Killer, peerName), text.Key, text.BossName, hitDamage);
        }
        else if (kind == ReportProtocol.EventDeathHit)
        {
            RecordDeathHitEvent(peerName, text, hitDamage);
        }
        else
        {
            RelayDiagnostics.Warning(
                "[Report] Ignored event report from " + sender + ": unknown kind " + kind + ".");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.RecordEvent: sender={sender}, kind={kind}, peerName={peerName}");
        }
    }

    /// <summary>
    ///     The player a hit belongs to. The creature is measured by the game that owns it, which is not always the
    ///     game of the player who landed the hit (two players fighting the same creature: only one of them owns it).
    ///     So the hit belongs to the player named in the payload, like the damage and kills of the activity batches;
    ///     the sender's own name is only the fallback when the payload has none.
    /// </summary>
    private static string HitterOf(string named, string senderName)
    {
        string hitter = string.IsNullOrWhiteSpace(named) ? senderName : named;

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.HitterOf: returns {hitter} (line 230) - named={named}, senderName={senderName}");
        }

        return hitter;
    }

    /// <summary>
    ///     The dying player is the sender, so their own connected character name is used, not anything they typed.
    ///     key is the killer's prefab name (empty for the environment), bossName the cause of death in English.
    /// </summary>
    private static void RecordDeathEvent(string peerName, EventText text)
    {
        ReportStats.RecordDeath(peerName);
        ReportStats.RecordMobDeath(peerName, text.Key, text.BossName);
        ReportStats.RecordDeathCause(peerName, text.BossName, text.Key);
        RelayDiagnostics.Info("[Report] Death received from '" + peerName + "': cause='" + text.BossName +
                              "', killer prefab='" + text.Key + "'.");

        // killer is the killer's object key when a boss did it (empty from an older game, and for every other
        // death).
        if (!string.IsNullOrWhiteSpace(text.Killer))
        {
            ReportStats.RecordBossPlayerKill(text.Key, text.Killer);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.RecordDeathEvent: peerName={peerName}, key={text.Key}, cause={text.BossName}");
        }
    }

    /// <summary>
    ///     The finishing hit of the death the sender reported just before: key is the damage type, bossName the cause
    ///     of death exactly as that death sent it, killer the killer's prefab name (empty for the environment, and from
    ///     an older game). The dying player is the sender, so their own connected name is used.
    /// </summary>
    private static void RecordDeathHitEvent(string peerName, EventText text, float hitDamage)
    {
        ReportStats.RecordDeathHit(peerName, text.BossName, text.Killer, hitDamage, text.Key);
        RelayDiagnostics.Info("[Report] Finishing hit received from '" + peerName + "': cause='" + text.BossName +
                              "', damage=" + Math.Round(hitDamage).ToString(CultureInfo.InvariantCulture) +
                              ", type='" + text.Key + "'.");

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportRpc.RecordDeathHitEvent: peerName={peerName}, damage={hitDamage}, type={text.Key}");
        }
    }
}
