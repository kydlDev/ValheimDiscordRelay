// ReportWindow.DeathCauses.cs - The "death causes" tables of the report window

using System;
using System.Collections.Generic;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Presentation.Report;

public partial class ReportWindow
{
    /// <summary>
    ///     The Death causes tab: "Most common death causes on the server" first, then one "Most common death causes by
    ///     player X" table per player who died. Columns: Cause name | Finishing hit/damage | Amount, and for the server
    ///     table also Highest amount by who: the player who died of that cause the most times (the amount is the total
    ///     over all players). Cells wrap instead of being cut with "...", and the name column is never narrower than
    ///     its longest name needs.
    /// </summary>
    private bool BuildDeathCauses()
    {
        VisualElement content = _scroll.Content;

        AddDeathCausesTable(content, "Most common death causes on the server", GetTopFive(_data.DeathCauses),
            _data.DeathCauseHits, true);

        foreach (ReportPlayer player in _deathPlayers)
        {
            string title = "Most common death causes by player " + player.Name +
                           (IsYou(player.Name) ? "  (you)" : string.Empty);
            AddDeathCausesTable(content, title, GetTopFive(player.DeathCauses), player.DeathCauseHits, false);
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.BuildDeathCauses:229", Number2,
                    $"ReportWindow.BuildDeathCauses: returns true (line 229) - returns {true}");
            }

            return true;
        }
    }

    private void AddDeathCausesTable(VisualElement content, string title, KeyValuePair<string, int>[] top,
        Dictionary<string, ReportDeathHit> hits, bool serverTable)
    {
        AddTableHeading(content, title);
        float nameMinWidth = NameColumnWidth(top);

        VisualElement head = MakeFlexRow("vdr-table-header");
        head.style.minHeight = HeaderHeight;
        head.Add(WrappedNameCell("Cause name", "vdr-head-cell", null, nameMinWidth));
        head.Add(WrappedFixedCell("Finishing hit/damage", "vdr-head-cell", true, DeathHitWidth, null));
        head.Add(WrappedFixedCell("Amount", "vdr-head-cell", true, MobsAmountWidth, null));
        if (serverTable)
        {
            head.Add(WrappedFixedCell("Highest amount by who", "vdr-head-cell", false, DeathByWhoWidth, null));
        }

        content.Add(head);

        if (top.Length == 0)
        {
            AddEmptyRow(content, "No player has died yet.");
        }

        bool details = _data != null && _data.HasDeathCauseDetails;

        for (int i = 0; i < top.Length; i++)
        {
            string hitText = DeathHitText(UsableDeathHit(details, hits, top[i].Key));
            string who = serverTable ? NamedIn(details, _data.DeathCauseMostBy, top[i].Key) : null;
            AddDeathCausesRow(content, top[i], i, nameMinWidth, hitText, serverTable, who);
        }

        content.Add(MakeBlock(TableGap));

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddDeathCausesTable", Number2,
                $"ReportWindow.AddDeathCausesTable: title={title}, rows={top.Length}, serverTable={serverTable}");
        }
    }

    private void AddDeathCausesRow(VisualElement content, KeyValuePair<string, int> entry, int index,
        float nameMinWidth, string hitText, bool serverTable, string who)
    {
        VisualElement row = MakeFlexRow(RowStyle(index));

        row.Add(WrappedNameCell(entry.Key, "vdr-cell", null, nameMinWidth));
        row.Add(WrappedFixedCell(hitText, "vdr-cell", true, DeathHitWidth, null));
        row.Add(WrappedFixedCell(entry.Value.ToString("N0", Inv), "vdr-cell", true, MobsAmountWidth, null));

        if (serverTable)
        {
            bool hasWho = who != null;
            row.Add(WrappedFixedCell(hasWho ? who : "-", "vdr-cell", false, DeathByWhoWidth,
                hasWho && IsYou(who) ? "vdr-you" : null));
        }

        content.Add(row);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddDeathCausesRow", Number2,
                $"ReportWindow.AddDeathCausesRow: name={entry.Key}, amount={entry.Value}, who={who}");
        }
    }

    /// <summary>The finishing hit of the cause when the report has details and it did damage, else null.</summary>
    private static ReportDeathHit UsableDeathHit(bool details, Dictionary<string, ReportDeathHit> hits, string key)
    {
        ReportDeathHit hit = null;
        if (details && hits != null)
        {
            hits.TryGetValue(key, out hit);
        }

        ReportDeathHit usable = hit != null && hit.Damage > 0.0 ? hit : null;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.UsableDeathHit", Number2,
                $"ReportWindow.UsableDeathHit: returns {usable} (line 384) - key={key}, details={details}");
        }

        return usable;
    }

    private static string DeathHitText(ReportDeathHit hit)
    {
        string text = "-";
        if (hit != null)
        {
            string hitType = string.IsNullOrEmpty(hit.Type) ? string.Empty : " " + hit.Type;
            text = Math.Round(hit.Damage).ToString("N0", Inv) + hitType;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.DeathHitText", Number2,
                $"ReportWindow.DeathHitText: returns {text} (line 390)");
        }

        return text;
    }

    /// <summary>
    ///     How much room the Death causes tab needs: one table for the server and one per player, each with at least
    ///     one row.
    /// </summary>
    private float DeathCausesContentHeight()
    {
        float height = MobsTableHeight(GetTopFive(_data.DeathCauses).Length);
        foreach (ReportPlayer player in _deathPlayers)
        {
            height += MobsTableHeight(GetTopFive(player.DeathCauses).Length);
        }

        {
            float deathCausesContentHeight = height;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.DeathCausesContentHeight:298", Number2,
                    $"ReportWindow.DeathCausesContentHeight: returns {deathCausesContentHeight} (line 298)");
            }

            return deathCausesContentHeight;
        }
    }
}
