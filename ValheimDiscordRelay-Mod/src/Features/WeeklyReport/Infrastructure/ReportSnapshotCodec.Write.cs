// ReportSnapshotCodec.Write.cs - The writing half of the codec (server side), split out so the class stays under the
// ...

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Presentation.Report;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>The writing half of the codec (server side), split out so the class stays under the size limit.</summary>
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class ReportSnapshotCodec
{
    // ---------------------------------------------------------------- writing (server side)

    internal static void Write(ZPackage package, ReportWindowData data)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.Write", Number2,
                $"ReportSnapshotCodec.Write(package={package}, data={data})");
        }

        package.Write(ReportProtocol.ProtocolVersion);
        package.Write(data.Status);

        if (data.Status != ReportProtocol.SnapshotStatusOk)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.Write:21", Number2,
                    $"ReportSnapshotCodec.Write: returns (line 21) - inputs (package={package}, data={data})");
            }

            return;
        }

        package.Write(data.ServerName ?? string.Empty);
        package.Write(data.StartUtc.Ticks);
        package.Write(data.EndUtc.Ticks);
        package.Write(data.NextDueUtc.Ticks);

        package.Write(data.JoinedTotal);
        package.Write(data.KillsTotal);
        package.Write(data.DeathsTotal);
        package.Write(data.BossTotal);
        package.Write(data.HiddenPlayers);

        package.Write(data.TopDamageName ?? string.Empty);
        package.Write(data.TopDamage);

        package.Write(data.Players.Count);
        foreach (ReportPlayer player in data.Players)
        {
            package.Write(player.Name ?? string.Empty);
            package.Write(player.Joined);
            package.Write(player.MobKills);
            package.Write(player.Deaths);
            package.Write(player.Damage);
            package.Write(player.HighestHitDamage);
            package.Write(player.HighestHitWeapon ?? string.Empty);
            package.Write(player.HighestHitEnemy ?? string.Empty);
            WriteCounts(package, player.MobKillsByType);
            WriteCounts(package, player.DeathsByMob);
            WriteCounts(package, player.DeathCauses);
        }

        WriteCounts(package, data.MobKillsByType);
        WriteCounts(package, data.DeathsByMob);
        WriteCounts(package, data.DeathCauses);

        package.Write(data.BossKills.Count);
        foreach (ReportBossKill kill in data.BossKills)
        {
            package.Write(kill.Boss ?? string.Empty);
            package.Write(kill.Killer ?? string.Empty);
            package.Write(kill.TimeUtc.Ticks);
        }

        // Everything below is the extension block: older builds stop reading before it.
        package.Write(ReportProtocol.SnapshotExtensionVersion);
        foreach (ReportPlayer player in data.Players)
        {
            package.Write(player.BossesKilled);
        }

        foreach (ReportBossKill kill in data.BossKills)
        {
            package.Write(kill.PlayerKills);
            package.Write(kill.HighestHit);
            package.Write(kill.HighestHitBy ?? string.Empty);
            package.Write(kill.HighestHitWeapon ?? string.Empty);
        }

        // Second extension block: the best hit per kind of mob.
        package.Write(ReportProtocol.SnapshotMobHitExtensionVersion);
        foreach (ReportPlayer player in data.Players)
        {
            package.Write(player.MobBestHits.Count);
            foreach (KeyValuePair<string, double> hit in player.MobBestHits)
            {
                package.Write(hit.Key ?? string.Empty);
                package.Write(hit.Value);
            }
        }

        package.Write(data.MobBestHits.Count);
        foreach (KeyValuePair<string, ReportMobHit> hit in data.MobBestHits)
        {
            package.Write(hit.Key ?? string.Empty);
            package.Write(hit.Value.Damage);
            package.Write(hit.Value.By ?? string.Empty);
        }

        // Third extension block: who died to each of the top mobs most often.
        package.Write(ReportProtocol.SnapshotKillerMobExtensionVersion);
        package.Write(data.MobMostDeaths.Count);
        foreach (KeyValuePair<string, string> entry in data.MobMostDeaths)
        {
            package.Write(entry.Key ?? string.Empty);
            package.Write(entry.Value ?? string.Empty);
        }

        // Fourth extension block: the finishing hit of the top causes of death, and who died of each most often.
        package.Write(ReportProtocol.SnapshotDeathCauseExtensionVersion);
        foreach (ReportPlayer player in data.Players)
        {
            WriteDeathHits(package, player.DeathCauseHits);
        }

        WriteDeathHits(package, data.DeathCauseHits);

        package.Write(data.DeathCauseMostBy.Count);
        foreach (KeyValuePair<string, string> entry in data.DeathCauseMostBy)
        {
            package.Write(entry.Key ?? string.Empty);
            package.Write(entry.Value ?? string.Empty);
        }
    }

    private static void WriteDeathHits(ZPackage package, Dictionary<string, ReportDeathHit> hits)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.WriteDeathHits", Number2,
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
