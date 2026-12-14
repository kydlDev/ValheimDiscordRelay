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
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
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
    internal static ReportWindowData FromSnapshot(ReportSnapshot snapshot, string serverName, DateTime nextDueUtc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.FromSnapshot", Number2,
                $"ReportSnapshotCodec.FromSnapshot(snapshot={snapshot}, serverName={serverName}, " +
                $"nextDueUtc={nextDueUtc})");
        }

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

        // A player is listed if they joined or did anything at all this period: killed a mob or a boss, died or dealt
        // damage. (The Discord table keeps its own, shorter rule.)
        var rows = new List<ReportPlayer>();
        foreach (ReportPlayer player in snapshot.Players)
        {
            if (player.Joined || player.MobKills > 0 || player.Deaths > 0 || player.BossesKilled > 0 ||
                player.Damage > 0.0)
            {
                rows.Add(player);
            }
        }

        // Most kills first, then most deaths, then alphabetical (same order as the Discord table).
        rows.Sort((a, b) =>
        {
            int byKills = b.MobKills.CompareTo(a.MobKills);
            if (byKills != 0)
            {
                int fromSnapshot = byKills;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.FromSnapshot:119", Number2,
                        $"ReportSnapshotCodec.FromSnapshot: returns {fromSnapshot} (line 119)");
                }

                return fromSnapshot;
            }

            int byDeaths = b.Deaths.CompareTo(a.Deaths);
            if (byDeaths != 0)
            {
                int fromSnapshotResult = byDeaths;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.FromSnapshot:123", Number2,
                        $"ReportSnapshotCodec.FromSnapshot: returns {fromSnapshotResult} (line 123)");
                }

                return fromSnapshotResult;
            }

            {
                int fromSnapshotValue = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.FromSnapshot:125", Number2,
                        $"ReportSnapshotCodec.FromSnapshot: returns {fromSnapshotValue} (line 125)");
                }

                return fromSnapshotValue;
            }
        });

        if (rows.Count > ReportProtocol.MaxSnapshotPlayers)
        {
            data.HiddenPlayers = rows.Count - ReportProtocol.MaxSnapshotPlayers;
            rows.RemoveRange(ReportProtocol.MaxSnapshotPlayers, data.HiddenPlayers);
        }

        // The window gets its own copy of each row, with the ranking tables cut to the top entries (the snapshot itself
        // is left as it is).
        foreach (ReportPlayer player in rows)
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

            data.Players.Add(copy);
        }

        // Combined rankings: summed over every player (also the ones left out of the list above), then cut.
        var allMobKills = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var allDeathsByMob = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var allDeathCauses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (ReportPlayer player in snapshot.Players)
        {
            AddAll(allMobKills, player.MobKillsByType);
            AddAll(allDeathsByMob, player.DeathsByMob);
            AddAll(allDeathCauses, player.DeathCauses);
        }

        CopyTop(allMobKills, data.MobKillsByType);
        CopyTop(allDeathsByMob, data.DeathsByMob);
        CopyTop(allDeathCauses, data.DeathCauses);

        // Combined best hit per mob in the combined top five: the highest of every player's best hit on that kind of
        // mob, and who landed it (ties: the first player in the snapshot's order keeps it).
        foreach (string mob in data.MobKillsByType.Keys)
        {
            ReportMobHit best = null;
            foreach (ReportPlayer player in snapshot.Players)
            {
                double damage;
                if (!player.MobBestHits.TryGetValue(mob, out damage) || damage <= 0.0)
                {
                    continue;
                }

                if (best == null || damage > best.Damage)
                {
                    best = new ReportMobHit { Damage = damage, By = player.Name ?? string.Empty };
                }
            }

            if (best != null)
            {
                data.MobBestHits[mob] = best;
            }
        }

        // Death causes: the biggest finishing hit of each cause in the combined top five (the highest of every
        // player's), and who died of that cause most often. Worked out over EVERY player of the snapshot, not only the
        // rows kept for the window.
        data.HasDeathCauseDetails = true;
        foreach (string cause in data.DeathCauses.Keys)
        {
            ReportDeathHit best = null;
            foreach (ReportPlayer player in snapshot.Players)
            {
                ReportDeathHit finishing;
                if (!player.DeathCauseHits.TryGetValue(cause, out finishing) || finishing.Damage <= 0.0)
                {
                    continue;
                }

                if (best == null || finishing.Damage > best.Damage)
                {
                    best = new ReportDeathHit { Damage = finishing.Damage, Type = finishing.Type ?? string.Empty };
                }
            }

            if (best != null)
            {
                data.DeathCauseHits[cause] = best;
            }

            string who = MostDeathsBy(snapshot.Players, cause, DeathCausesOf);
            if (who.Length > 0)
            {
                data.DeathCauseMostBy[cause] = who;
            }
        }

        // Who died to each of the mobs in the combined "killed players" top five most often (bosses included, they are
        // mobs in DeathsByMob like any other). Worked out over EVERY player of the snapshot, not only the rows kept for
        // the window.
        data.HasKillerMobDetails = true;
        foreach (string mob in data.DeathsByMob.Keys)
        {
            string who = MostDeathsBy(snapshot.Players, mob, DeathsByMobOf);
            if (who.Length > 0)
            {
                data.MobMostDeaths[mob] = who;
            }
        }

        // The most recent boss kills, still in the order they happened.
        int skip = Math.Max(0, snapshot.BossKills.Count - ReportProtocol.MaxSnapshotBossKills);
        for (int i = skip; i < snapshot.BossKills.Count; i++)
        {
            data.BossKills.Add(snapshot.BossKills[i]);
        }

        {
            ReportWindowData fromSnapshot2 = data;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.FromSnapshot:245", Number2,
                    $"ReportSnapshotCodec.FromSnapshot: returns {fromSnapshot2} (line 245)");
            }

            return fromSnapshot2;
        }
    }

    /// <summary>
    ///     The name of the player who died to <paramref name="mob" /> (a mob or a cause of death, whichever
    ///     <paramref name="counts" />
    ///     picks from each player) the most times; empty when nobody did. Players tied for the most deaths are all
    ///     named (alphabetically, at most ReportProtocol.MaxMostDeathsNames, then "+N more"), because with a few deaths
    ///     a tie is the usual case and naming only one of them would be arbitrary.
    /// </summary>
    internal static string MostDeathsBy(List<ReportPlayer> players, string mob,
        Func<ReportPlayer, Dictionary<string, int>> counts)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.MostDeathsBy", Number2,
                $"ReportSnapshotCodec.MostDeathsBy(players={players}, mob={mob}, counts={counts})");
        }

        int best = 0;
        var names = new List<string>();
        foreach (ReportPlayer player in players)
        {
            int deaths;
            if (string.IsNullOrEmpty(player.Name) || !counts(player).TryGetValue(mob, out deaths) || deaths <= 0)
            {
                continue;
            }

            if (deaths > best)
            {
                best = deaths;
                names.Clear();
            }

            if (deaths == best)
            {
                names.Add(player.Name);
            }
        }

        if (names.Count == 0)
        {
            string mostDeathsBy = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.MostDeathsBy:276", Number2,
                    $"ReportSnapshotCodec.MostDeathsBy: returns {mostDeathsBy} (line 276)");
            }

            return mostDeathsBy;
        }

        names.Sort(StringComparer.OrdinalIgnoreCase);

        int shown = Math.Min(names.Count, ReportProtocol.MaxMostDeathsNames);
        string text = string.Join(", ", names.GetRange(0, shown).ToArray());
        if (names.Count > shown)
        {
            text += " +" + (names.Count - shown).ToString(CultureInfo.InvariantCulture) + " more";
        }

        {
            string mostDeathsByResult = text.Length > ReportProtocol.MaxMostDeathsChars
                ? text.Substring(0, ReportProtocol.MaxMostDeathsChars)
                : text;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.MostDeathsBy:285", Number2,
                    $"ReportSnapshotCodec.MostDeathsBy: returns {mostDeathsByResult} (line 285)");
            }

            return mostDeathsByResult;
        }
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
