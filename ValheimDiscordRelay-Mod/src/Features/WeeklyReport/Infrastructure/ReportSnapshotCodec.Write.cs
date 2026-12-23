// ReportSnapshotCodec.Write.cs - The writing half of the codec (server side), split out so the class stays under the
// ...

using System.Collections.Generic;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Presentation.Report;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>The writing half of the codec (server side), split out so the class stays under the size limit.</summary>
internal static partial class ReportSnapshotCodec
{
    // ---------------------------------------------------------------- writing (server side)

    internal static void Write(ZPackage package, ReportWindowData data)
    {
        package.Write(ReportProtocol.ProtocolVersion);
        package.Write(data.Status);
        bool usable = data.Status == ReportProtocol.SnapshotStatusOk;
        if (usable)
        {
            WriteTotals(package, data);
            WritePlayers(package, data.Players);
            WriteCounts(package, data.MobKillsByType);
            WriteCounts(package, data.DeathsByMob);
            WriteCounts(package, data.DeathCauses);
            WriteBossKills(package, data.BossKills);

            // Everything below is an extension block: older builds stop reading before it.
            WriteBossExtension(package, data);
            WriteMobHitExtension(package, data);

            // Third extension block: who died to each of the top mobs most often.
            package.Write(ReportProtocol.SnapshotKillerMobExtensionVersion);
            WriteTexts(package, data.MobMostDeaths);
            WriteDeathCauseExtension(package, data);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.Write", LogSeconds,
                $"ReportSnapshotCodec.Write: package={package}, data={data}, usable={usable}");
        }
    }

    private static void WriteText(ZPackage package, string entry)
    {
        package.Write(entry ?? string.Empty);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.WriteText", LogSeconds, $"ReportSnapshotCodec.WriteText: entry={entry}");
        }
    }

    private static void WriteTexts(ZPackage package, Dictionary<string, string> texts)
    {
        package.Write(texts.Count);
        foreach (KeyValuePair<string, string> entry in texts)
        {
            WriteText(package, entry.Key);
            WriteText(package, entry.Value);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.WriteTexts", LogSeconds,
                $"ReportSnapshotCodec.WriteTexts: {texts.Count} entries");
        }
    }

    private static void WriteTotals(ZPackage package, ReportWindowData data)
    {
        WriteText(package, data.ServerName);
        package.Write(data.StartUtc.Ticks);
        package.Write(data.EndUtc.Ticks);
        package.Write(data.NextDueUtc.Ticks);

        package.Write(data.JoinedTotal);
        package.Write(data.KillsTotal);
        package.Write(data.DeathsTotal);
        package.Write(data.BossTotal);
        package.Write(data.HiddenPlayers);

        WriteText(package, data.TopDamageName);
        package.Write(data.TopDamage);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.WriteTotals", LogSeconds,
                $"ReportSnapshotCodec.WriteTotals: server={data.ServerName}, kills={data.KillsTotal}");
        }
    }

    private static void WritePlayers(ZPackage package, List<ReportPlayer> players)
    {
        package.Write(players.Count);
        foreach (ReportPlayer player in players)
        {
            WriteText(package, player.Name);
            package.Write(player.Joined);
            package.Write(player.MobKills);
            package.Write(player.Deaths);
            package.Write(player.Damage);
            package.Write(player.HighestHitDamage);
            WriteText(package, player.HighestHitWeapon);
            WriteText(package, player.HighestHitEnemy);
            WriteCounts(package, player.MobKillsByType);
            WriteCounts(package, player.DeathsByMob);
            WriteCounts(package, player.DeathCauses);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.WritePlayers", LogSeconds,
                $"ReportSnapshotCodec.WritePlayers: {players.Count} player(s)");
        }
    }

    private static void WriteBossKills(ZPackage package, List<ReportBossKill> kills)
    {
        package.Write(kills.Count);
        foreach (ReportBossKill kill in kills)
        {
            WriteText(package, kill.Boss);
            WriteText(package, kill.Killer);
            package.Write(kill.TimeUtc.Ticks);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.WriteBossKills", LogSeconds,
                $"ReportSnapshotCodec.WriteBossKills: {kills.Count} kill(s)");
        }
    }

    private static void WriteBossExtension(ZPackage package, ReportWindowData data)
    {
        package.Write(ReportProtocol.SnapshotExtensionVersion);
        foreach (ReportPlayer player in data.Players)
        {
            package.Write(player.BossesKilled);
        }

        foreach (ReportBossKill kill in data.BossKills)
        {
            package.Write(kill.PlayerKills);
            package.Write(kill.HighestHit);
            WriteText(package, kill.HighestHitBy);
            WriteText(package, kill.HighestHitWeapon);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.WriteBossExtension", LogSeconds,
                $"ReportSnapshotCodec.WriteBossExtension: {data.BossKills.Count} kill(s)");
        }
    }

    /// <summary>Second extension block: the best hit per kind of mob.</summary>
    private static void WriteMobHitExtension(ZPackage package, ReportWindowData data)
    {
        package.Write(ReportProtocol.SnapshotMobHitExtensionVersion);
        foreach (ReportPlayer player in data.Players)
        {
            package.Write(player.MobBestHits.Count);
            foreach (KeyValuePair<string, double> hit in player.MobBestHits)
            {
                WriteText(package, hit.Key);
                package.Write(hit.Value);
            }
        }

        package.Write(data.MobBestHits.Count);
        foreach (KeyValuePair<string, ReportMobHit> hit in data.MobBestHits)
        {
            WriteText(package, hit.Key);
            package.Write(hit.Value.Damage);
            WriteText(package, hit.Value.By);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.WriteMobHitExtension", LogSeconds,
                $"ReportSnapshotCodec.WriteMobHitExtension: {data.MobBestHits.Count} mob(s)");
        }
    }

    /// <summary>
    ///     Fourth extension block: the finishing hit of the top causes of death, and who died of each most often.
    /// </summary>
    private static void WriteDeathCauseExtension(ZPackage package, ReportWindowData data)
    {
        package.Write(ReportProtocol.SnapshotDeathCauseExtensionVersion);
        foreach (ReportPlayer player in data.Players)
        {
            WriteDeathHits(package, player.DeathCauseHits);
        }

        WriteDeathHits(package, data.DeathCauseHits);
        WriteTexts(package, data.DeathCauseMostBy);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.WriteDeathCauseExtension", LogSeconds,
                $"ReportSnapshotCodec.WriteDeathCauseExtension: {data.DeathCauseHits.Count} cause(s)");
        }
    }

    private static void WriteDeathHits(ZPackage package, Dictionary<string, ReportDeathHit> hits)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.WriteDeathHits", LogSeconds,
                $"ReportSnapshotCodec.WriteDeathHits(package={package}, hits={hits})");
        }

        package.Write(hits.Count);
        foreach (KeyValuePair<string, ReportDeathHit> hit in hits)
        {
            package.Write(hit.Key ?? string.Empty);
            package.Write(hit.Value.Damage);
            package.Write(hit.Value.Type ?? string.Empty);
        }
    }
}
