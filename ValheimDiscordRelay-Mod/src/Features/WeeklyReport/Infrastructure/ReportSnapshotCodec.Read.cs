// ReportSnapshotCodec.Read.cs - Reads a snapshot reply. Returns null when it cannot be understood (other protocol ...

using System;
using System.Collections.Generic;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Presentation.Report;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportSnapshotCodec
{
    // ---------------------------------------------------------------- reading (client side)

    /// <summary>
    ///     Reads a snapshot reply. Returns null when it cannot be understood (other protocol version, bad counts).
    /// </summary>
    internal static ReportWindowData Read(ZPackage package)
    {
        ReportWindowData read = null;
        if (package.ReadInt() == ReportProtocol.ProtocolVersion)
        {
            read = ReadBody(package);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.Read:83", LogSeconds,
                $"ReportSnapshotCodec.Read: returns {read} (line 83) - inputs (package={package})");
        }

        return read;
    }

    /// <summary>The reply after its protocol version: the status, then (when it is OK) the report itself.</summary>
    private static ReportWindowData ReadBody(ZPackage package)
    {
        var data = new ReportWindowData();
        data.Status = package.ReadInt();

        ReportWindowData body = data;
        if (data.Status == ReportProtocol.SnapshotStatusOk)
        {
            body = ReadReport(package, data);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadBody", LogSeconds,
                $"ReportSnapshotCodec.ReadBody: returns {body} (line 26) - inputs (status={data.Status})");
        }

        return body;
    }

    /// <summary>The report of an OK reply; null when the player or boss count is not believable.</summary>
    private static ReportWindowData ReadReport(ZPackage package, ReportWindowData data)
    {
        ReadTotals(package, data);

        ReportWindowData report = null;
        int playerCount = package.ReadInt();
        if (IsCount(playerCount, ReportProtocol.MaxSnapshotPlayers))
        {
            ReadPlayers(package, data, playerCount);
            ReadCounts(package, data.MobKillsByType);
            ReadCounts(package, data.DeathsByMob);
            ReadCounts(package, data.DeathCauses);

            int bossCount = package.ReadInt();
            if (IsCount(bossCount, ReportProtocol.MaxSnapshotBossKills))
            {
                ReadBossKills(package, data, bossCount);
                ReadExtensions(package, data);
                report = data;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadReport", LogSeconds,
                $"ReportSnapshotCodec.ReadReport: returns {report} (line 44) - inputs (playerCount={playerCount})");
        }

        return report;
    }

    private static void ReadTotals(ZPackage package, ReportWindowData data)
    {
        data.ServerName = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxServerNameChars);
        data.StartUtc = TicksToUtc(package.ReadLong());
        data.EndUtc = TicksToUtc(package.ReadLong());
        data.NextDueUtc = TicksToUtc(package.ReadLong());

        data.JoinedTotal = ClampCount(package.ReadInt());
        data.KillsTotal = ClampCount(package.ReadInt());
        data.DeathsTotal = ClampCount(package.ReadInt());
        data.BossTotal = ClampCount(package.ReadInt());
        data.HiddenPlayers = ClampCount(package.ReadInt());

        data.TopDamageName = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
        data.TopDamage = ClampDamage(package.ReadDouble());
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadTotals", LogSeconds,
                $"ReportSnapshotCodec.ReadTotals: server={data.ServerName}, topDamage={data.TopDamage}");
        }
    }

    private static bool IsCount(int count, int max)
    {
        bool valid = count >= 0 && count <= max;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.IsCount", LogSeconds,
                $"ReportSnapshotCodec.IsCount: returns {valid} (line 68) - inputs (count={count}, max={max})");
        }

        return valid;
    }

    private static void ReadPlayers(ZPackage package, ReportWindowData data, int playerCount)
    {
        for (int i = 0; i < playerCount; i++)
        {
            var player = new ReportPlayer();
            player.Name = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            player.Joined = package.ReadBool();
            player.MobKills = ClampCount(package.ReadInt());
            player.Deaths = ClampCount(package.ReadInt());
            player.Damage = ClampDamage(package.ReadDouble());
            player.HighestHitDamage = ClampDamage(package.ReadDouble());
            player.HighestHitWeapon = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            player.HighestHitEnemy = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            ReadCounts(package, player.MobKillsByType);
            ReadCounts(package, player.DeathsByMob);
            ReadCounts(package, player.DeathCauses);
            data.Players.Add(player);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadPlayers", LogSeconds,
                $"ReportSnapshotCodec.ReadPlayers: read {data.Players.Count} players (wanted {playerCount})");
        }
    }

    private static void ReadBossKills(ZPackage package, ReportWindowData data, int bossCount)
    {
        for (int i = 0; i < bossCount; i++)
        {
            var kill = new ReportBossKill();
            kill.Boss = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            kill.Killer = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            kill.TimeUtc = TicksToUtc(package.ReadLong());
            data.BossKills.Add(kill);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadBossKills", LogSeconds,
                $"ReportSnapshotCodec.ReadBossKills: read {data.BossKills.Count} boss kills (wanted {bossCount})");
        }
    }

    /// <summary>
    ///     Each block follows the one before it: when one is missing (an older server) there is nothing to look for
    ///     after it.
    /// </summary>
    private static void ReadExtensions(ZPackage package, ReportWindowData data)
    {
        bool all = ReadExtension(package, data) && ReadMobHitExtension(package, data) &&
                   ReadKillerMobExtension(package, data);
        if (all)
        {
            ReadDeathCauseExtension(package, data);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadExtensions", LogSeconds,
                $"ReportSnapshotCodec.ReadExtensions: allBlocks={all}");
        }
    }

    /// <summary>
    ///     Reads the extension block after the boss list. A reply from a server of an older build ends before it:
    ///     reading past the end of the package throws, which only means "nothing more to read" here. Nothing is applied
    ///     unless the whole block was read, so a half-readable block never gives half-filled numbers.
    /// </summary>
    private static bool ReadExtension(ZPackage package, ReportWindowData data)
    {
        bool ok = false;
        try
        {
            ok = TryReadExtension(package, data);
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportSnapshotCodec.Read.131: caught {caught.GetType().FullName}: {caught.Message}");
            }

            RelayDiagnostics.Debug("[Report] The report reply has no per-boss numbers (the server is an older build).");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadExtension:134", LogSeconds,
                $"ReportSnapshotCodec.ReadExtension: returns {ok} (line 134) - inputs (package={package}, " +
                $"data={data})");
        }

        return ok;
    }

    private static bool TryReadExtension(ZPackage package, ReportWindowData data)
    {
        bool ok = package.ReadInt() == ReportProtocol.SnapshotExtensionVersion;
        if (ok)
        {
            int[] bossesKilled = new int[data.Players.Count];
            for (int i = 0; i < bossesKilled.Length; i++)
            {
                bossesKilled[i] = ClampCount(package.ReadInt());
            }

            BossDetails details = ReadBossDetails(package, data.BossKills.Count);
            ApplyBossDetails(data, bossesKilled, details);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.TryReadExtension", LogSeconds,
                $"ReportSnapshotCodec.TryReadExtension: returns {ok} (line 97) - players={data.Players.Count}");
        }

        return ok;
    }

    private static BossDetails ReadBossDetails(ZPackage package, int bossCount)
    {
        var details = new BossDetails();
        details.PlayersKilled = new int[bossCount];
        details.HighestHit = new double[bossCount];
        details.HitBy = new string[bossCount];
        details.HitWeapon = new string[bossCount];
        for (int i = 0; i < bossCount; i++)
        {
            details.PlayersKilled[i] = ClampCount(package.ReadInt());
            details.HighestHit[i] = ClampDamage(package.ReadDouble());
            details.HitBy[i] = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            details.HitWeapon[i] = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadBossDetails", LogSeconds,
                $"ReportSnapshotCodec.ReadBossDetails: returns {bossCount} rows (line 112)");
        }

        return details;
    }

    private static void ApplyBossDetails(ReportWindowData data, int[] bossesKilled, BossDetails details)
    {
        for (int i = 0; i < bossesKilled.Length; i++)
        {
            data.Players[i].BossesKilled = bossesKilled[i];
        }

        for (int i = 0; i < details.PlayersKilled.Length; i++)
        {
            ReportBossKill kill = data.BossKills[i];
            kill.PlayerKills = details.PlayersKilled[i];
            kill.HighestHit = details.HighestHit[i];
            kill.HighestHitBy = details.HitBy[i];
            kill.HighestHitWeapon = details.HitWeapon[i];
        }

        data.HasBossDetails = true;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ApplyBossDetails", LogSeconds,
                $"ReportSnapshotCodec.ApplyBossDetails: players={bossesKilled.Length}, bosses={details.HitBy.Length}");
        }
    }

    /// <summary>
    ///     Reads the second extension block (the best hit per kind of mob). Same rules as ReadExtension: a reply
    ///     without it simply ends here, and nothing is applied unless the whole block was read.
    /// </summary>
    private static bool ReadMobHitExtension(ZPackage package, ReportWindowData data)
    {
        bool ok = false;
        try
        {
            ok = TryReadMobHitExtension(package, data);
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportSnapshotCodec.Read.195: caught {caught.GetType().FullName}: {caught.Message}");
            }

            RelayDiagnostics.Debug("[Report] The report reply has no per-mob hits (the server is an older build).");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadMobHitExtension:197", LogSeconds,
                $"ReportSnapshotCodec.ReadMobHitExtension: returns {ok} (line 197) - inputs (package={package}, " +
                $"data={data})");
        }

        return ok;
    }

    private static bool TryReadMobHitExtension(ZPackage package, ReportWindowData data)
    {
        Dictionary<string, double>[] perPlayer = null;
        Dictionary<string, ReportMobHit> combined = null;
        bool ok = package.ReadInt() == ReportProtocol.SnapshotMobHitExtensionVersion &&
                  ReadPlayerMobHits(package, data.Players.Count, out perPlayer) &&
                  ReadCombinedMobHits(package, out combined);
        if (ok)
        {
            for (int i = 0; i < perPlayer.Length; i++)
            {
                foreach (KeyValuePair<string, double> hit in perPlayer[i])
                {
                    data.Players[i].MobBestHits[hit.Key] = hit.Value;
                }
            }

            foreach (KeyValuePair<string, ReportMobHit> hit in combined)
            {
                data.MobBestHits[hit.Key] = hit.Value;
            }

            data.HasMobHitDetails = true;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.TryReadMobHitExtension", LogSeconds,
                $"ReportSnapshotCodec.TryReadMobHitExtension: returns {ok} (line 192) - inputs " +
                $"(players={data.Players.Count})");
        }

        return ok;
    }

    /// <summary>The best hit per mob of every player; false when a count in the block is not believable.</summary>
    private static bool ReadPlayerMobHits(ZPackage package, int playerCount,
        out Dictionary<string, double>[] perPlayer)
    {
        perPlayer = new Dictionary<string, double>[playerCount];
        bool ok = true;
        for (int i = 0; ok && i < perPlayer.Length; i++)
        {
            perPlayer[i] = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

            int count = package.ReadInt();
            ok = IsCount(count, MaxReadRankEntries);
            if (ok)
            {
                ReadMobDamages(package, count, perPlayer[i]);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadPlayerMobHits", LogSeconds,
                $"ReportSnapshotCodec.ReadPlayerMobHits: returns {ok} (line 157) - inputs (players={playerCount})");
        }

        return ok;
    }

    private static void ReadMobDamages(ZPackage package, int count, Dictionary<string, double> hits)
    {
        for (int j = 0; j < count; j++)
        {
            string mob = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            double damage = ClampDamage(package.ReadDouble());
            if (!string.IsNullOrWhiteSpace(mob) && damage > 0.0)
            {
                hits[mob] = damage;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadMobDamages", LogSeconds,
                $"ReportSnapshotCodec.ReadMobDamages: read {count} entries, kept {hits.Count}");
        }
    }

    /// <summary>The best hit per mob over all players; false when its count is not believable.</summary>
    private static bool ReadCombinedMobHits(ZPackage package, out Dictionary<string, ReportMobHit> combined)
    {
        combined = new Dictionary<string, ReportMobHit>(StringComparer.OrdinalIgnoreCase);
        int combinedCount = package.ReadInt();
        bool ok = IsCount(combinedCount, MaxReadRankEntries);
        for (int j = 0; ok && j < combinedCount; j++)
        {
            string mob = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            double damage = ClampDamage(package.ReadDouble());
            string by = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            if (!string.IsNullOrWhiteSpace(mob) && damage > 0.0)
            {
                combined[mob] = new ReportMobHit { Damage = damage, By = by ?? string.Empty };
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadCombinedMobHits", LogSeconds,
                $"ReportSnapshotCodec.ReadCombinedMobHits: returns {ok} (line 171) - inputs (count={combinedCount})");
        }

        return ok;
    }

    /// <summary>The per-boss numbers of the first extension block, held until the whole block has been read.</summary>
    private sealed class BossDetails
    {
        internal int[] PlayersKilled { get; set; }

        internal double[] HighestHit { get; set; }

        internal string[] HitBy { get; set; }

        internal string[] HitWeapon { get; set; }
    }
}
