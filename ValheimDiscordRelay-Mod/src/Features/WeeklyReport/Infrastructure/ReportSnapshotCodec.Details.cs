// ReportSnapshotCodec.Details.cs - The combined rankings and the per-mob and per-cause details of the window data

using System;
using System.Collections.Generic;
using System.Globalization;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Presentation.Report;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportSnapshotCodec
{
    /// <summary>Combined rankings: summed over every player (also the ones left out of the list), then cut.</summary>
    private static void AddCombinedRankings(ReportSnapshot snapshot, ReportWindowData data)
    {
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.AddCombinedRankings", LogSeconds,
                $"ReportSnapshotCodec.AddCombinedRankings: mobs={data.MobKillsByType.Count}, " +
                $"killers={data.DeathsByMob.Count}, causes={data.DeathCauses.Count}");
        }
    }

    /// <summary>
    ///     Combined best hit per mob in the combined top five: the highest of every player's best hit on that kind of
    ///     mob, and who landed it (ties: the first player in the snapshot's order keeps it).
    /// </summary>
    private static void AddMobBestHits(ReportSnapshot snapshot, ReportWindowData data)
    {
        foreach (string mob in data.MobKillsByType.Keys)
        {
            ReportMobHit best = BestMobHit(snapshot.Players, mob);
            if (best != null)
            {
                data.MobBestHits[mob] = best;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.AddMobBestHits", LogSeconds,
                $"ReportSnapshotCodec.AddMobBestHits: hits={data.MobBestHits.Count}");
        }
    }

    private static ReportMobHit BestMobHit(List<ReportPlayer> players, string mob)
    {
        ReportMobHit best = null;
        foreach (ReportPlayer player in players)
        {
            double damage;
            if (player.MobBestHits.TryGetValue(mob, out damage) && damage > 0.0 &&
                (best == null || damage > best.Damage))
            {
                best = new ReportMobHit { Damage = damage, By = player.Name ?? string.Empty };
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.BestMobHit", LogSeconds,
                $"ReportSnapshotCodec.BestMobHit: returns {best} (line 277) - mob={mob}");
        }

        return best;
    }

    /// <summary>
    ///     Death causes: the biggest finishing hit of each cause in the combined top five (the highest of every
    ///     player's), and who died of that cause most often. Worked out over EVERY player of the snapshot, not only the
    ///     rows kept for the window.
    /// </summary>
    private static void AddDeathCauseDetails(ReportSnapshot snapshot, ReportWindowData data)
    {
        data.HasDeathCauseDetails = true;
        foreach (string cause in data.DeathCauses.Keys)
        {
            ReportDeathHit best = BestFinishingHit(snapshot.Players, cause);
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.AddDeathCauseDetails", LogSeconds,
                $"ReportSnapshotCodec.AddDeathCauseDetails: causes={data.DeathCauses.Count}, " +
                $"hits={data.DeathCauseHits.Count}");
        }
    }

    private static ReportDeathHit BestFinishingHit(List<ReportPlayer> players, string cause)
    {
        ReportDeathHit best = null;
        foreach (ReportPlayer player in players)
        {
            ReportDeathHit finishing;
            if (player.DeathCauseHits.TryGetValue(cause, out finishing) && finishing.Damage > 0.0 &&
                (best == null || finishing.Damage > best.Damage))
            {
                best = new ReportDeathHit { Damage = finishing.Damage, Type = finishing.Type ?? string.Empty };
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.BestFinishingHit", LogSeconds,
                $"ReportSnapshotCodec.BestFinishingHit: returns {best} (line 300) - cause={cause}");
        }

        return best;
    }

    /// <summary>
    ///     Who died to each of the mobs in the combined "killed players" top five most often (bosses included, they are
    ///     mobs in DeathsByMob like any other). Worked out over EVERY player of the snapshot, not only the rows kept
    ///     for the window.
    /// </summary>
    private static void AddKillerMobDetails(ReportSnapshot snapshot, ReportWindowData data)
    {
        data.HasKillerMobDetails = true;
        foreach (string mob in data.DeathsByMob.Keys)
        {
            string who = MostDeathsBy(snapshot.Players, mob, DeathsByMobOf);
            if (who.Length > 0)
            {
                data.MobMostDeaths[mob] = who;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.AddKillerMobDetails", LogSeconds,
                $"ReportSnapshotCodec.AddKillerMobDetails: killers={data.DeathsByMob.Count}, " +
                $"mostDeaths={data.MobMostDeaths.Count}");
        }
    }

    /// <summary>
    ///     The name of the player who died to <paramref name="mob" /> (a mob or a cause of death, whichever
    ///     <paramref name="counts" /> picks from each player) the most times; empty when nobody did. Players tied for
    ///     the most deaths are all named (alphabetically, at most ReportProtocol.MaxMostDeathsNames, then "+N more"),
    ///     because with a few deaths a tie is the usual case and naming only one of them would be arbitrary.
    /// </summary>
    internal static string MostDeathsBy(List<ReportPlayer> players, string mob,
        Func<ReportPlayer, Dictionary<string, int>> counts)
    {
        List<string> names = TopDeathNames(players, mob, counts);
        string mostDeathsBy = string.Empty;

        if (names.Count > 0)
        {
            names.Sort(StringComparer.OrdinalIgnoreCase);

            int shown = Math.Min(names.Count, ReportProtocol.MaxMostDeathsNames);
            string text = string.Join(", ", names.GetRange(0, shown).ToArray());
            if (names.Count > shown)
            {
                text += " +" + (names.Count - shown).ToString(CultureInfo.InvariantCulture) + " more";
            }

            mostDeathsBy = text.Length > ReportProtocol.MaxMostDeathsChars
                ? text.Substring(0, ReportProtocol.MaxMostDeathsChars)
                : text;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.MostDeathsBy", LogSeconds,
                $"ReportSnapshotCodec.MostDeathsBy: returns {mostDeathsBy} (line 408) - mob={mob}");
        }

        return mostDeathsBy;
    }

    /// <summary>The players tied for the most deaths to <paramref name="mob" />; empty if none.</summary>
    private static List<string> TopDeathNames(List<ReportPlayer> players, string mob,
        Func<ReportPlayer, Dictionary<string, int>> counts)
    {
        int best = 0;
        var names = new List<string>();
        foreach (ReportPlayer player in players)
        {
            int deaths;
            if (!string.IsNullOrEmpty(player.Name) && counts(player).TryGetValue(mob, out deaths) && deaths > 0)
            {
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
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.TopDeathNames", LogSeconds,
                $"ReportSnapshotCodec.TopDeathNames: returns {names.Count} names (line 364) - mob={mob}, best={best}");
        }

        return names;
    }
}
