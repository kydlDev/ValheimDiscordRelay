// ReportSnapshotCodec.cs - Builds a ReportWindowData and moves it over the wire. Reply layout (all written with ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Presentation.Report;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>
///     Builds a ReportWindowData and moves it over the wire. Reply layout (all written with ZPackage): int version, int
///     status status ok only, then: string serverName, long startTicks, long endTicks, long nextDueTicks (UTC ticks)
///     int joinedTotal, int killsTotal, int deathsTotal, int bossTotal, int hiddenPlayers string topDamageName, double
///     topDamage int playerCount, then playerCount x { string name, bool joined, int mobKills, int deaths, double
///     damage, double highestHitDamage, string highestHitWeapon, string highestHitEnemy,
///     3 ranking tables: mobs killed, deaths by mob, death causes }
///     3 combined ranking tables (same three) a ranking table is: int count, then count x { string name, int value },
///     at most MaxSnapshotRankEntries entries
///     int bossCount, then bossCount x { string boss, string killer, long timeTicks }
///     then, from this build on, an extension block (a reader of an older build stops before it and never sees it, a
///     reader of this build finds it missing in a reply from an older server and copes): int extensionVersion
///     (ReportProtocol.SnapshotExtensionVersion) playerCount x { int bossesKilled } (same order as the players above)
///     bossCount x { int playersKilled, double highestHit, string hitBy, string hitWeapon } (same order as the bosses
///     above) then a second extension block, only after the first one was written (a reader that finds the first block
///     missing does not look for it): int extensionVersion (ReportProtocol.SnapshotMobHitExtensionVersion) playerCount
///     x { int n, n x { string mob, double highestHit } } (the mobs of that player's top five; same order as the
///     players) int n, n x { string mob, double highestHit, string hitBy } (the mobs of the combined top five) then a
///     third extension block, only after the second one was read completely: int extensionVersion
///     (ReportProtocol.SnapshotKillerMobExtensionVersion) int n, n x { string mob, string who } (the mobs of the
///     combined top five that killed players; who = the player(s) who died to that mob most often, bosses included)
///     then a fourth extension block, only after the third one was read completely: int extensionVersion
///     (ReportProtocol.SnapshotDeathCauseExtensionVersion) playerCount x { int n, n x { string cause, double damage,
///     string type } } (the finishing hit of the causes in that player's top five; same order as the players) int n, n
///     x { string cause, double damage, string type } (the finishing hit of the causes in the combined top five) int n,
///     n x { string cause, string who } (the combined top five: the player(s) who died of that cause most often)
///     Reading never trusts the sender: unknown versions and absurd counts are rejected (null), strings are
///     length-capped, and every number is clamped to something the window can show.
/// </summary>
internal static partial class ReportSnapshotCodec
{
    private const int MaxReadRankEntries = 200;

    // ---------------------------------------------------------------- building (server side)

    /// <summary>
    ///     The window data for right now, or just a status when the feature is switched off. Server side only (it reads
    ///     ReportStats and the server name).
    /// </summary>
    internal static ReportWindowData BuildCurrent()
    {
        var data = new ReportWindowData();

        if (!ReportConfig.On)
        {
            data.Status = ReportProtocol.SnapshotStatusReportDisabled;
            {
                ReportWindowData buildCurrent = data;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.BuildCurrent:65", Number2,
                        $"ReportSnapshotCodec.BuildCurrent: returns {buildCurrent} (line 65)");
                }

                return buildCurrent;
            }
        }

        if (!ReportConfig.WindowOn)
        {
            data.Status = ReportProtocol.SnapshotStatusWindowDisabled;
            {
                ReportWindowData buildCurrentResult = data;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.BuildCurrent:71", Number2,
                        $"ReportSnapshotCodec.BuildCurrent: returns {buildCurrentResult} (line 71)");
                }

                return buildCurrentResult;
            }
        }

        ReportSnapshot snapshot = ReportStats.Snapshot();
        {
            ReportWindowData fromSnapshot = FromSnapshot(snapshot, ServerIdentity.GetServerDisplayName(),
                ReportSchedule.NextDueUtc(snapshot.StartUtc));
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.BuildCurrent:75", Number2,
                    $"ReportSnapshotCodec.BuildCurrent: returns {fromSnapshot} (line 75)");
            }

            return fromSnapshot;
        }
    }

    /// <summary>
    ///     Turns a frozen copy of the statistics into window data: only players who took part, most kills first,
    ///     capped.
    /// </summary>
    internal static ReportWindowData FromSnapshot(ReportSnapshot snapshot, string serverName, DateTimeOffset nextDueUtc)
    {
        var data = new ReportWindowData();
        data.Status = ReportProtocol.SnapshotStatusOk;
        data.ServerName = serverName ?? string.Empty;
        data.StartUtc = snapshot.StartUtc;
        data.EndUtc = snapshot.EndUtc;
        data.NextDueUtc = nextDueUtc;

        data.HasBossDetails = true;
        data.HasMobHitDetails = true;
        data.JoinedTotal = snapshot.JoinedCount;
        data.KillsTotal = snapshot.TotalMobKills;
        data.DeathsTotal = snapshot.TotalDeaths;
        data.BossTotal = snapshot.BossKills.Count;

        ReportPlayer top = snapshot.TopDamage();
        if (top != null)
        {
            data.TopDamageName = top.Name ?? string.Empty;
            data.TopDamage = top.Damage;
        }

        AddPlayerRows(snapshot, data);
        AddCombinedRankings(snapshot, data);
        AddMobBestHits(snapshot, data);
        AddDeathCauseDetails(snapshot, data);
        AddKillerMobDetails(snapshot, data);

        // The most recent boss kills, still in the order they happened.
        int skip = Math.Max(0, snapshot.BossKills.Count - ReportProtocol.MaxSnapshotBossKills);
        for (int i = skip; i < snapshot.BossKills.Count; i++)
        {
            data.BossKills.Add(snapshot.BossKills[i]);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.FromSnapshot", Number2,
                $"ReportSnapshotCodec.FromSnapshot: returns {data} (line 336) - players={data.Players.Count}, " +
                $"bossKills={data.BossKills.Count}");
        }

        return data;
    }

    /// <summary>
    ///     A player is listed if they joined or did anything at all this period: killed a mob or a boss, died or dealt
    ///     damage. (The Discord table keeps its own, shorter rule.)
    /// </summary>
    private static bool IsListed(ReportPlayer player)
    {
        bool didSomething = player.MobKills > 0 || player.Deaths > 0 || player.BossesKilled > 0;
        bool listed = player.Joined || didSomething || player.Damage > 0.0;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.IsListed", Number2,
                $"ReportSnapshotCodec.IsListed: returns {listed} (line 141) - player={player.Name}");
        }

        return listed;
    }

    /// <summary>Most kills first, then most deaths, then alphabetical (same order as the Discord table).</summary>
    private static int CompareListed(ReportPlayer a, ReportPlayer b)
    {
        int result = b.MobKills.CompareTo(a.MobKills);
        if (result == 0)
        {
            result = b.Deaths.CompareTo(a.Deaths);
        }

        if (result == 0)
        {
            result = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.CompareListed", Number2,
                $"ReportSnapshotCodec.CompareListed: returns {result} (line 151)");
        }

        return result;
    }

    private static void AddPlayerRows(ReportSnapshot snapshot, ReportWindowData data)
    {
        var rows = new List<ReportPlayer>();
        foreach (ReportPlayer player in snapshot.Players)
        {
            if (IsListed(player))
            {
                rows.Add(player);
            }
        }

        rows.Sort(CompareListed);

        if (rows.Count > ReportProtocol.MaxSnapshotPlayers)
        {
            data.HiddenPlayers = rows.Count - ReportProtocol.MaxSnapshotPlayers;
            rows.RemoveRange(ReportProtocol.MaxSnapshotPlayers, data.HiddenPlayers);
        }

        // The window gets its own copy of each row, with the ranking tables cut to the top entries (the snapshot
        // itself is left as it is).
        foreach (ReportPlayer player in rows)
        {
            data.Players.Add(CopyRow(player));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.AddPlayerRows", Number2,
                $"ReportSnapshotCodec.AddPlayerRows: rows={rows.Count}, hidden={data.HiddenPlayers}");
        }
    }

    private static ReportPlayer CopyRow(ReportPlayer player)
    {
        var copy = new ReportPlayer
        {
            Name = player.Name,
            Joined = player.Joined,
            MobKills = player.MobKills,
            Deaths = player.Deaths,
            Damage = player.Damage,
            BossesKilled = player.BossesKilled,
            HighestHitDamage = player.HighestHitDamage,
            HighestHitWeapon = player.HighestHitWeapon,
            HighestHitEnemy = player.HighestHitEnemy
        };
        CopyTop(player.MobKillsByType, copy.MobKillsByType);
        CopyTop(player.DeathsByMob, copy.DeathsByMob);
        CopyTop(player.DeathCauses, copy.DeathCauses);

        // The best hit on each of the mobs in the player's top five (every mob is tracked, only these are sent).
        foreach (string mob in copy.MobKillsByType.Keys)
        {
            double best;
            if (player.MobBestHits.TryGetValue(mob, out best) && best > 0.0)
            {
                copy.MobBestHits[mob] = best;
            }
        }

        // The finishing hit of each of the causes in the player's top five (every cause is tracked, only these are
        // sent).
        foreach (string cause in copy.DeathCauses.Keys)
        {
            ReportDeathHit finishing;
            if (player.DeathCauseHits.TryGetValue(cause, out finishing) && finishing.Damage > 0.0)
            {
                copy.DeathCauseHits[cause] = new ReportDeathHit
                {
                    Damage = finishing.Damage,
                    Type = finishing.Type ?? string.Empty
                };
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.CopyRow", Number2,
                $"ReportSnapshotCodec.CopyRow: returns {copy} (line 220) - player={player.Name}");
        }

        return copy;
    }

    internal static Dictionary<string, int> DeathsByMobOf(ReportPlayer player)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportSnapshotCodec.DeathsByMobOf(player={player})");
        }

        {
            Dictionary<string, int> deathsByMobOf = player.DeathsByMob;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportSnapshotCodec.DeathsByMobOf: returns {deathsByMobOf} (line 291)");
            }

            return deathsByMobOf;
        }
    }

    internal static Dictionary<string, int> DeathCausesOf(ReportPlayer player)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportSnapshotCodec.DeathCausesOf(player={player})");
        }

        {
            Dictionary<string, int> deathCausesOf = player.DeathCauses;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportSnapshotCodec.DeathCausesOf: returns {deathCausesOf} (line 297)");
            }

            return deathCausesOf;
        }
    }

    // ---------------------------------------------------------------- helpers
}
