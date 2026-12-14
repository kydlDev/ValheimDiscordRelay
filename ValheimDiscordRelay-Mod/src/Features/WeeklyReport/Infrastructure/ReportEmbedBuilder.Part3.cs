// ReportEmbedBuilder.Part3.cs - more members of ReportEmbedBuilder (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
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
    /// <summary>
    ///     "120 Blunt": the damage of the hit that killed the player and its type; "-" when it is not known.
    /// </summary>
    private static string FormatFinishingHit(ReportDeathHit hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.FormatFinishingHit", Number2,
                $"ReportEmbedBuilder.FormatFinishingHit(hit={hit})");
        }

        if (hit == null || hit.Damage <= 0.0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.FormatFinishingHit:304", Number2,
                    $"ReportEmbedBuilder.FormatFinishingHit: returns \"-\" (line 304) - inputs (hit={hit})");
            }

            return "-";
        }

        {
            string formatFinishingHit = Number(Math.Round(hit.Damage)) +
                                        (string.IsNullOrEmpty(hit.Type) ? string.Empty : " " + hit.Type);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.FormatFinishingHit:306", Number2,
                    $"ReportEmbedBuilder.FormatFinishingHit: returns {formatFinishingHit} (line 306)");
            }

            return formatFinishingHit;
        }
    }

    private static TabContent BuildHighestHitsTab(ReportSnapshot snapshot)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BuildHighestHitsTab", Number2,
                $"ReportEmbedBuilder.BuildHighestHitsTab(snapshot={snapshot})");
        }

        var tab = new TabContent
        {
            Name = "Highest hits",
            Color = ColorHighestHits,
            Legend = "Each player's biggest single hit of the week"
        };

        var rows = new List<ReportPlayer>();
        foreach (ReportPlayer player in snapshot.Players)
        {
            if (player.HighestHitDamage > 0.0)
            {
                rows.Add(player);
            }
        }

        if (rows.Count == 0)
        {
            tab.Note = "No single-hit damage recorded.";
            {
                TabContent buildHighestHitsTab = tab;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportEmbedBuilder.BuildHighestHitsTab:331", Number2,
                        $"ReportEmbedBuilder.BuildHighestHitsTab: returns {buildHighestHitsTab} (line 331)");
                }

                return buildHighestHitsTab;
            }
        }

        rows.Sort((a, b) =>
        {
            int damage = b.HighestHitDamage.CompareTo(a.HighestHitDamage);
            {
                int buildHighestHitsTabResult =
                    damage != 0 ? damage : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportEmbedBuilder.BuildHighestHitsTab:337", Number2,
                        $"ReportEmbedBuilder.BuildHighestHitsTab: returns {buildHighestHitsTabResult} (line 337)");
                }

                return buildHighestHitsTabResult;
            }
        });

        // One line per player; as many lines per field as fit, the next field continues the list.
        var value = new StringBuilder();
        bool firstField = true;

        foreach (ReportPlayer player in rows)
        {
            string line = "**" + BossCatalog.EscapeDiscordMarkdown(player.Name) + "** — " +
                          Number(Math.Round(player.HighestHitDamage)) +
                          " damage with " + BossCatalog.EscapeDiscordMarkdown(
                              string.IsNullOrEmpty(player.HighestHitWeapon)
                                  ? "Unknown weapon"
                                  : player.HighestHitWeapon) +
                          " on " + BossCatalog.EscapeDiscordMarkdown(string.IsNullOrEmpty(player.HighestHitEnemy)
                              ? "Unknown enemy"
                              : player.HighestHitEnemy);

            if (line.Length > FieldValueBudget)
            {
                line = line.Substring(0, FieldValueBudget - 1) + "…";
            }

            if (value.Length > 0 && value.Length + 1 + line.Length > FieldValueBudget)
            {
                tab.Fields.Add(new EmbedField(
                    firstField ? "Highest single hit — per player" : "Highest single hit — per player (cont.)",
                    value.ToString(), false));
                firstField = false;
                value.Length = 0;
            }

            if (value.Length > 0)
            {
                value.Append('\n');
            }

            value.Append(line);
        }

        if (value.Length > 0)
        {
            tab.Fields.Add(new EmbedField(
                firstField ? "Highest single hit — per player" : "Highest single hit — per player (cont.)",
                value.ToString(), false));
        }

        {
            TabContent buildHighestHitsTabValue = tab;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.BuildHighestHitsTab:370", Number2,
                    $"ReportEmbedBuilder.BuildHighestHitsTab: returns {buildHighestHitsTabValue} (line 370)");
            }

            return buildHighestHitsTabValue;
        }
    }
}
