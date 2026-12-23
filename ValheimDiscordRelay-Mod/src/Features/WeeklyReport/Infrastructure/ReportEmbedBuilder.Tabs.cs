// ReportEmbedBuilder.Tabs.cs - Report Embed Builder

using System;
using System.Collections.Generic;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportEmbedBuilder
{
    // ---------------------------------------------------------------- tab 3: Mobs killed

    private static TabContent BuildMobsKilledTab(ReportSnapshot snapshot)
    {
        var tab = new TabContent
        {
            Name = "Mobs killed",
            Color = ColorMobsKilled,
            Legend = "Highest hit received = the biggest single hit on that kind of mob"
        };

        KeyValuePair<string, int>[] serverTop = ReportEmbedText.TopFive(snapshot.MobKillsByType).ToArray();
        if (serverTop.Length == 0)
        {
            tab.Note = "No mobs have been killed yet.";
        }
        else
        {
            AddMobsKilledServerTable(tab, snapshot, serverTop);

            // One table per player who killed something: most kills first.
            List<ReportPlayer> players =
                PlayersWhere(snapshot, p => ReportEmbedText.TopFive(p.MobKillsByType).Count > 0);
            AddPlayerTables(tab, players, AddMobsKilledPlayerTable);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BuildMobsKilledTab", LogSeconds,
                $"ReportEmbedBuilder.BuildMobsKilledTab: returns {tab} (line 28) - inputs (snapshot={snapshot})");
        }

        return tab;
    }

    /// <summary>
    ///     Server table: the highest hit of every mob is the best of all players, and By who names that player.
    /// </summary>
    private static void AddMobsKilledServerTable(TabContent tab, ReportSnapshot snapshot,
        KeyValuePair<string, int>[] serverTop)
    {
        var serverCells = new List<string[]>();
        var mobNames = new List<string>();
        var whoNames = new List<string>();
        foreach (KeyValuePair<string, int> mob in serverTop)
        {
            double damage;
            string by;
            bool has = BestMobHit(snapshot, mob.Key, out damage, out by);

            mobNames.Add(mob.Key);
            whoNames.Add(has ? by : "-");
            serverCells.Add(new[]
            {
                mob.Key, Number(mob.Value), has ? Number(Math.Round(damage)) : "-", has && by.Length > 0 ? by : "-"
            });
        }

        Column[] serverColumns =
        {
            new("Name of mob", FitWidth(MinNameWidth, MaxNameWidth, mobNames), false),
            new("Amount", AmountWidth, true),
            new("Highest hit received", HitWidth, true),
            new("By who", FitWidth(6, MaxWhoWidth, whoNames), false)
        };
        AddTable(tab, "Top 5 most mobs killed on the server", serverColumns, serverCells);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.AddMobsKilledServerTable", LogSeconds,
                $"ReportEmbedBuilder.AddMobsKilledServerTable: rows={serverCells.Count}");
        }
    }

    private static void AddMobsKilledPlayerTable(TabContent tab, ReportPlayer player)
    {
        var cells = new List<string[]>();
        var names = new List<string>();
        foreach (KeyValuePair<string, int> mob in ReportEmbedText.TopFive(player.MobKillsByType))
        {
            double hit;
            bool has = player.MobBestHits.TryGetValue(mob.Key, out hit) && hit > 0.0;
            names.Add(mob.Key);
            cells.Add(new[] { mob.Key, Number(mob.Value), has ? Number(Math.Round(hit)) : "-" });
        }

        Column[] columns =
        {
            new("Name of mob", FitWidth(MinNameWidth, MaxNameWidth, names), false),
            new("Amount", AmountWidth, true),
            new("Highest hit received", HitWidth, true)
        };
        AddTable(tab, "Top 5 most mobs killed by " + BossCatalog.EscapeDiscordMarkdown(player.Name), columns, cells);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.AddMobsKilledPlayerTable", LogSeconds,
                $"ReportEmbedBuilder.AddMobsKilledPlayerTable: player={player.Name}, rows={cells.Count}");
        }
    }

    /// <summary>The players that pass the filter, in the snapshot's order.</summary>
    private static List<ReportPlayer> PlayersWhere(ReportSnapshot snapshot, Func<ReportPlayer, bool> keep)
    {
        var players = new List<ReportPlayer>();
        foreach (ReportPlayer player in snapshot.Players)
        {
            if (keep(player))
            {
                players.Add(player);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.PlayersWhere", LogSeconds,
                $"ReportEmbedBuilder.PlayersWhere: returns {players.Count} players (line 120)");
        }

        return players;
    }

    /// <summary>One table per player, up to the limit of the tab; the rest are only counted in a note.</summary>
    private static void AddPlayerTables(TabContent tab, List<ReportPlayer> players,
        Action<TabContent, ReportPlayer> addTable)
    {
        int shown = 0;
        int omitted = 0;
        foreach (ReportPlayer player in players)
        {
            if (shown >= MaxPlayerTablesPerTab)
            {
                omitted++;
            }
            else
            {
                addTable(tab, player);
                shown++;
            }
        }

        AddOmittedNote(tab, omitted);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.AddPlayerTables", LogSeconds,
                $"ReportEmbedBuilder.AddPlayerTables: shown={shown}, omitted={omitted}");
        }
    }

    /// <summary>
    ///     The biggest single hit any player landed on <paramref name="mob" />, and who landed it (ties: the first
    ///     player keeps it).
    /// </summary>
    private static bool BestMobHit(ReportSnapshot snapshot, string mob, out double damage, out string by)
    {
        damage = 0.0;
        by = string.Empty;
        bool found = false;

        foreach (ReportPlayer player in snapshot.Players)
        {
            double hit;
            bool landed = player.MobBestHits.TryGetValue(mob, out hit) && hit > 0.0;

            if (landed && (!found || hit > damage))
            {
                found = true;
                damage = hit;
                by = player.Name ?? string.Empty;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BestMobHit", LogSeconds,
                $"ReportEmbedBuilder.BestMobHit: returns {found} (line 116) - mob={mob}, damage={damage}, by={by}");
        }

        return found;
    }

    // ---------------------------------------------------------------- tab 4: Killer mobs

    private static TabContent BuildKillerMobsTab(ReportSnapshot snapshot)
    {
        var tab = new TabContent
        {
            Name = "Killer mobs",
            Color = ColorKillerMobs,
            Legend = "Most deaths by whom = who died to that mob most (bosses included)"
        };

        KeyValuePair<string, int>[] serverTop = ReportEmbedText.TopFive(snapshot.DeathsByMob).ToArray();
        if (serverTop.Length == 0)
        {
            tab.Note = "No player has been killed by a mob yet.";
        }
        else
        {
            AddKillerMobsServerTable(tab, snapshot, serverTop);

            // One table per player who died to a mob: the players who died most first.
            List<ReportPlayer> players = PlayersWhere(snapshot, p => p.DeathsByMob.Count > 0);
            SortByDeaths(players);
            AddPlayerTables(tab, players, AddKillerMobsPlayerTable);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BuildKillerMobsTab", LogSeconds,
                $"ReportEmbedBuilder.BuildKillerMobsTab: returns {tab} (line 195) - inputs (snapshot={snapshot})");
        }

        return tab;
    }

    private static void AddKillerMobsServerTable(TabContent tab, ReportSnapshot snapshot,
        KeyValuePair<string, int>[] serverTop)
    {
        var serverCells = new List<string[]>();
        var mobNames = new List<string>();
        var whoNames = new List<string>();
        foreach (KeyValuePair<string, int> mob in serverTop)
        {
            // Over every player, bosses included (they are mobs in DeathsByMob like any other).
            string who = ReportSnapshotCodec.MostDeathsBy(snapshot.Players, mob.Key, ReportSnapshotCodec.DeathsByMobOf);
            mobNames.Add(mob.Key);
            whoNames.Add(who.Length > 0 ? who : "-");
            serverCells.Add(new[] { mob.Key, Number(mob.Value), who.Length > 0 ? who : "-" });
        }

        Column[] serverColumns =
        {
            new("Name of mob", FitWidth(MinNameWidth, MaxNameWidth, mobNames), false),
            new("Amount", AmountWidth, true),
            new("Most deaths by whom", FitWidth(11, MaxWhoWidth, whoNames), false)
        };
        AddTable(tab, "Top 5 mobs that killed players on the server", serverColumns, serverCells);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.AddKillerMobsServerTable", LogSeconds,
                $"ReportEmbedBuilder.AddKillerMobsServerTable: rows={serverCells.Count}");
        }
    }

    private static void AddKillerMobsPlayerTable(TabContent tab, ReportPlayer player)
    {
        var cells = new List<string[]>();
        var names = new List<string>();
        foreach (KeyValuePair<string, int> mob in ReportEmbedText.TopFive(player.DeathsByMob))
        {
            names.Add(mob.Key);
            cells.Add(new[] { mob.Key, Number(mob.Value) });
        }

        Column[] columns =
        {
            new("Name of mob", FitWidth(MinNameWidth, MaxNameWidth, names), false),
            new("Amount", AmountWidth, true)
        };
        AddTable(tab, "Top 5 mobs that killed " + BossCatalog.EscapeDiscordMarkdown(player.Name), columns, cells);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.AddKillerMobsPlayerTable", LogSeconds,
                $"ReportEmbedBuilder.AddKillerMobsPlayerTable: player={player.Name}, rows={cells.Count}");
        }
    }

    // ---------------------------------------------------------------- tab 5: Death causes

    private static TabContent BuildDeathCausesTab(ReportSnapshot snapshot)
    {
        var tab = new TabContent
        {
            Name = "Death causes",
            Color = ColorDeathCauses,
            Legend = "Finishing hit/damage = the hit that killed the player (the biggest one per cause)"
        };

        KeyValuePair<string, int>[] serverTop = ReportEmbedText.TopFive(snapshot.DeathCauses).ToArray();
        if (serverTop.Length == 0)
        {
            tab.Note = "No player has died yet.";
        }
        else
        {
            AddDeathCausesServerTable(tab, snapshot, serverTop);

            List<ReportPlayer> players = PlayersWhere(snapshot, p => p.DeathCauses.Count > 0);
            SortByDeaths(players);
            AddPlayerTables(tab, players, AddDeathCausesPlayerTable);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BuildDeathCausesTab", LogSeconds,
                $"ReportEmbedBuilder.BuildDeathCausesTab: returns {tab} (line 296) - inputs (snapshot={snapshot})");
        }

        return tab;
    }

    private static void AddDeathCausesServerTable(TabContent tab, ReportSnapshot snapshot,
        KeyValuePair<string, int>[] serverTop)
    {
        var serverCells = new List<string[]>();
        var causeNames = new List<string>();
        var hitTexts = new List<string>();
        var whoNames = new List<string>();
        foreach (KeyValuePair<string, int> cause in serverTop)
        {
            string who =
                ReportSnapshotCodec.MostDeathsBy(snapshot.Players, cause.Key, ReportSnapshotCodec.DeathCausesOf);
            string hit = FormatFinishingHit(BiggestFinishingHit(snapshot, cause.Key));

            causeNames.Add(cause.Key);
            hitTexts.Add(hit);
            whoNames.Add(who.Length > 0 ? who : "-");
            serverCells.Add(new[] { cause.Key, hit, Number(cause.Value), who.Length > 0 ? who : "-" });
        }

        Column[] serverColumns =
        {
            new("Cause name", FitWidth(10, 16, causeNames), false),
            new("Finishing hit/damage", FitWidth(10, 14, hitTexts), true),
            new("Amount", AmountWidth, true),
            new("Highest amount by who", FitWidth(9, 16, whoNames), false)
        };
        AddTable(tab, "Most common death causes on the server", serverColumns, serverCells);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.AddDeathCausesServerTable", LogSeconds,
                $"ReportEmbedBuilder.AddDeathCausesServerTable: rows={serverCells.Count}");
        }
    }

    /// <summary>The biggest finishing hit of this cause over every player, or null when none was recorded.</summary>
    private static ReportDeathHit BiggestFinishingHit(ReportSnapshot snapshot, string cause)
    {
        ReportDeathHit best = null;
        foreach (ReportPlayer player in snapshot.Players)
        {
            ReportDeathHit finishing;
            bool recorded = player.DeathCauseHits.TryGetValue(cause, out finishing) && finishing.Damage > 0.0;

            if (recorded && (best == null || finishing.Damage > best.Damage))
            {
                best = finishing;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BiggestFinishingHit", LogSeconds,
                $"ReportEmbedBuilder.BiggestFinishingHit: returns {best} (line 330) - inputs (cause={cause})");
        }

        return best;
    }

    private static void AddDeathCausesPlayerTable(TabContent tab, ReportPlayer player)
    {
        var cells = new List<string[]>();
        var names = new List<string>();
        var hits = new List<string>();
        foreach (KeyValuePair<string, int> cause in ReportEmbedText.TopFive(player.DeathCauses))
        {
            ReportDeathHit finishing;
            player.DeathCauseHits.TryGetValue(cause.Key, out finishing);
            string hit = FormatFinishingHit(finishing);

            names.Add(cause.Key);
            hits.Add(hit);
            cells.Add(new[] { cause.Key, hit, Number(cause.Value) });
        }

        Column[] columns =
        {
            new("Cause name", FitWidth(10, 20, names), false),
            new("Finishing hit/damage", FitWidth(10, 14, hits), true),
            new("Amount", AmountWidth, true)
        };
        AddTable(tab, "Most common death causes by player " + BossCatalog.EscapeDiscordMarkdown(player.Name),
            columns, cells);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.AddDeathCausesPlayerTable", LogSeconds,
                $"ReportEmbedBuilder.AddDeathCausesPlayerTable: player={player.Name}, rows={cells.Count}");
        }
    }

    // ---------------------------------------------------------------- tab 6: Highest hits
}
