// ReportEmbedBuilder.Tabs.cs - Report Embed Builder

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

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
internal static partial class ReportEmbedBuilder
{
    // ---------------------------------------------------------------- tab 3: Mobs killed

    private static TabContent BuildMobsKilledTab(ReportSnapshot snapshot)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BuildMobsKilledTab", Number2,
                $"ReportEmbedBuilder.BuildMobsKilledTab(snapshot={snapshot})");
        }

        var tab = new TabContent
        {
            Name = "Mobs killed",
            Color = ColorMobsKilled,
            Legend = "Highest hit received = the biggest single hit on that kind of mob"
        };

        List<KeyValuePair<string, int>> serverTop = ReportEmbedText.TopFive(snapshot.MobKillsByType);
        if (serverTop.Count == 0)
        {
            tab.Note = "No mobs have been killed yet.";
            {
                TabContent buildMobsKilledTab = tab;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportEmbedBuilder.BuildMobsKilledTab:28", Number2,
                        $"ReportEmbedBuilder.BuildMobsKilledTab: returns {buildMobsKilledTab} (line 28)");
                }

                return buildMobsKilledTab;
            }
        }

        // Server table: the highest hit of every mob is the best of all players, and By who names that player.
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

        // One table per player who killed something: most kills first.
        int shown = 0;
        int omitted = 0;
        foreach (ReportPlayer player in snapshot.Players)
        {
            List<KeyValuePair<string, int>> top = ReportEmbedText.TopFive(player.MobKillsByType);
            if (top.Count == 0)
            {
                continue;
            }

            if (shown >= MaxPlayerTablesPerTab)
            {
                omitted++;
                continue;
            }

            var cells = new List<string[]>();
            var names = new List<string>();
            foreach (KeyValuePair<string, int> mob in top)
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
            AddTable(tab, "Top 5 most mobs killed by " + BossCatalog.EscapeDiscordMarkdown(player.Name), columns,
                cells);
            shown++;
        }

        AddOmittedNote(tab, omitted);
        {
            TabContent buildMobsKilledTabResult = tab;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.BuildMobsKilledTab:91", Number2,
                    $"ReportEmbedBuilder.BuildMobsKilledTab: returns {buildMobsKilledTabResult} (line 91)");
            }

            return buildMobsKilledTabResult;
        }
    }

    /// <summary>
    ///     The biggest single hit any player landed on <paramref name="mob" />, and who landed it (ties: the first
    ///     player keeps it).
    /// </summary>
    private static bool BestMobHit(ReportSnapshot snapshot, string mob, out double damage, out string by)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BestMobHit", Number2,
                $"ReportEmbedBuilder.BestMobHit(snapshot={snapshot}, mob={mob})");
        }

        damage = 0.0;
        by = string.Empty;
        bool found = false;

        foreach (ReportPlayer player in snapshot.Players)
        {
            double hit;
            if (!player.MobBestHits.TryGetValue(mob, out hit) || hit <= 0.0)
            {
                continue;
            }

            if (!found || hit > damage)
            {
                found = true;
                damage = hit;
                by = player.Name ?? string.Empty;
            }
        }

        {
            bool bestMobHit = found;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.BestMobHit:116", Number2,
                    $"ReportEmbedBuilder.BestMobHit: returns {bestMobHit} (line 116)");
            }

            return bestMobHit;
        }
    }

    // ---------------------------------------------------------------- tab 4: Killer mobs

    private static TabContent BuildKillerMobsTab(ReportSnapshot snapshot)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BuildKillerMobsTab", Number2,
                $"ReportEmbedBuilder.BuildKillerMobsTab(snapshot={snapshot})");
        }

        var tab = new TabContent
        {
            Name = "Killer mobs",
            Color = ColorKillerMobs,
            Legend = "Most deaths by whom = who died to that mob most (bosses included)"
        };

        List<KeyValuePair<string, int>> serverTop = ReportEmbedText.TopFive(snapshot.DeathsByMob);
        if (serverTop.Count == 0)
        {
            tab.Note = "No player has been killed by a mob yet.";
            {
                TabContent buildKillerMobsTab = tab;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportEmbedBuilder.BuildKillerMobsTab:135", Number2,
                        $"ReportEmbedBuilder.BuildKillerMobsTab: returns {buildKillerMobsTab} (line 135)");
                }

                return buildKillerMobsTab;
            }
        }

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

        // One table per player who died to a mob: the players who died most first.
        var players = new List<ReportPlayer>();
        foreach (ReportPlayer player in snapshot.Players)
        {
            if (player.DeathsByMob.Count > 0)
            {
                players.Add(player);
            }
        }

        SortByDeaths(players);

        int shown = 0;
        int omitted = 0;
        foreach (ReportPlayer player in players)
        {
            if (shown >= MaxPlayerTablesPerTab)
            {
                omitted++;
                continue;
            }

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
            shown++;
        }

        AddOmittedNote(tab, omitted);
        {
            TabContent buildKillerMobsTabResult = tab;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.BuildKillerMobsTab:195", Number2,
                    $"ReportEmbedBuilder.BuildKillerMobsTab: returns {buildKillerMobsTabResult} (line 195)");
            }

            return buildKillerMobsTabResult;
        }
    }

    // ---------------------------------------------------------------- tab 5: Death causes

    private static TabContent BuildDeathCausesTab(ReportSnapshot snapshot)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BuildDeathCausesTab", Number2,
                $"ReportEmbedBuilder.BuildDeathCausesTab(snapshot={snapshot})");
        }

        var tab = new TabContent
        {
            Name = "Death causes",
            Color = ColorDeathCauses,
            Legend = "Finishing hit/damage = the hit that killed the player (the biggest one per cause)"
        };

        List<KeyValuePair<string, int>> serverTop = ReportEmbedText.TopFive(snapshot.DeathCauses);
        if (serverTop.Count == 0)
        {
            tab.Note = "No player has died yet.";
            {
                TabContent buildDeathCausesTab = tab;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportEmbedBuilder.BuildDeathCausesTab:214", Number2,
                        $"ReportEmbedBuilder.BuildDeathCausesTab: returns {buildDeathCausesTab} (line 214)");
                }

                return buildDeathCausesTab;
            }
        }

        var serverCells = new List<string[]>();
        var causeNames = new List<string>();
        var hitTexts = new List<string>();
        var whoNames = new List<string>();
        foreach (KeyValuePair<string, int> cause in serverTop)
        {
            // The biggest finishing hit of this cause over every player, and who died of it most often.
            ReportDeathHit best = null;
            foreach (ReportPlayer player in snapshot.Players)
            {
                ReportDeathHit finishing;
                if (!player.DeathCauseHits.TryGetValue(cause.Key, out finishing) || finishing.Damage <= 0.0)
                {
                    continue;
                }

                if (best == null || finishing.Damage > best.Damage)
                {
                    best = finishing;
                }
            }

            string who =
                ReportSnapshotCodec.MostDeathsBy(snapshot.Players, cause.Key, ReportSnapshotCodec.DeathCausesOf);
            string hit = FormatFinishingHit(best);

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

        var players = new List<ReportPlayer>();
        foreach (ReportPlayer player in snapshot.Players)
        {
            if (player.DeathCauses.Count > 0)
            {
                players.Add(player);
            }
        }

        SortByDeaths(players);

        int shown = 0;
        int omitted = 0;
        foreach (ReportPlayer player in players)
        {
            if (shown >= MaxPlayerTablesPerTab)
            {
                omitted++;
                continue;
            }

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
            shown++;
        }

        AddOmittedNote(tab, omitted);
        {
            TabContent buildDeathCausesTabResult = tab;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.BuildDeathCausesTab:296", Number2,
                    $"ReportEmbedBuilder.BuildDeathCausesTab: returns {buildDeathCausesTabResult} (line 296)");
            }

            return buildDeathCausesTabResult;
        }
    }

    // ---------------------------------------------------------------- tab 6: Highest hits
}
