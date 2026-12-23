// ReportEmbedBuilder.Part3.cs - more members of ReportEmbedBuilder (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportEmbedBuilder
{
    /// <summary>
    ///     "120 Blunt": the damage of the hit that killed the player and its type; "-" when it is not known.
    /// </summary>
    private static string FormatFinishingHit(ReportDeathHit hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.FormatFinishingHit", LogSeconds,
                $"ReportEmbedBuilder.FormatFinishingHit(hit={hit})");
        }

        if (hit == null || hit.Damage <= 0.0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.FormatFinishingHit:304", LogSeconds,
                    $"ReportEmbedBuilder.FormatFinishingHit: returns \"-\" (line 304) - inputs (hit={hit})");
            }

            return "-";
        }

        {
            string formatFinishingHit = Number(Math.Round(hit.Damage)) +
                                        (string.IsNullOrEmpty(hit.Type) ? string.Empty : " " + hit.Type);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.FormatFinishingHit:306", LogSeconds,
                    $"ReportEmbedBuilder.FormatFinishingHit: returns {formatFinishingHit} (line 306)");
            }

            return formatFinishingHit;
        }
    }

    private static TabContent BuildHighestHitsTab(ReportSnapshot snapshot)
    {
        var tab = new TabContent
        {
            Name = "Highest hits",
            Color = ColorHighestHits,
            Legend = "Each player's biggest single hit of the week"
        };

        List<ReportPlayer> rows = snapshot.Players.FindAll(player => player.HighestHitDamage > 0.0);
        rows.Sort(CompareHighestHits);
        if (rows.Count == 0)
        {
            tab.Note = "No single-hit damage recorded.";
        }

        // One line per player; as many lines per field as fit, the next field continues the list.
        var value = new StringBuilder();
        foreach (ReportPlayer player in rows)
        {
            string line = HighestHitLine(player);
            if (value.Length > 0 && value.Length + 1 + line.Length > FieldValueBudget)
            {
                AddHighestHitsField(tab, value);
            }

            value.Append(value.Length > 0 ? "\n" : string.Empty).Append(line);
        }

        if (value.Length > 0)
        {
            AddHighestHitsField(tab, value);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BuildHighestHitsTab", LogSeconds,
                $"ReportEmbedBuilder.BuildHighestHitsTab: {rows.Count} row(s): returns {tab}");
        }

        return tab;
    }

    /// <summary>The biggest hit first; players with the same number by name.</summary>
    private static int CompareHighestHits(ReportPlayer a, ReportPlayer b)
    {
        int order = b.HighestHitDamage.CompareTo(a.HighestHitDamage);
        if (order == 0)
        {
            order = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.CompareHighestHits", LogSeconds,
                $"ReportEmbedBuilder.CompareHighestHits: {a.Name} and {b.Name}: returns {order}");
        }

        return order;
    }

    private static string HighestHitLine(ReportPlayer player)
    {
        string weapon = string.IsNullOrEmpty(player.HighestHitWeapon) ? "Unknown weapon" : player.HighestHitWeapon;
        string enemy = string.IsNullOrEmpty(player.HighestHitEnemy) ? "Unknown enemy" : player.HighestHitEnemy;
        string line = "**" + BossCatalog.EscapeDiscordMarkdown(player.Name) + "** - " +
                      Number(Math.Round(player.HighestHitDamage)) + " damage with " +
                      BossCatalog.EscapeDiscordMarkdown(weapon) + " on " + BossCatalog.EscapeDiscordMarkdown(enemy);
        if (line.Length > FieldValueBudget)
        {
            line = line.Substring(0, FieldValueBudget - 1) + ".";
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.HighestHitLine", LogSeconds,
                $"ReportEmbedBuilder.HighestHitLine: returns {line}");
        }

        return line;
    }

    /// <summary>Puts the collected lines into the next field of the tab and empties them.</summary>
    private static void AddHighestHitsField(TabContent tab, StringBuilder value)
    {
        string title = tab.Fields.Count == 0
            ? "Highest single hit - per player"
            : "Highest single hit - per player (cont.)";
        tab.Fields.Add(new EmbedField(title, value.ToString(), false));
        value.Length = 0;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.AddHighestHitsField", LogSeconds,
                $"ReportEmbedBuilder.AddHighestHitsField: title={title}, fields={tab.Fields.Count}");
        }
    }
}
