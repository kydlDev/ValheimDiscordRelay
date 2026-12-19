// ReportWindow.Tables.cs - The Mobs killed tab: "Top 5 most mobs killed on the server" first, then one "Top 5 ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Presentation.Report;

public sealed partial class ReportWindow
{
    /// <summary>
    ///     The Mobs killed tab: "Top 5 most mobs killed on the server" first, then one "Top 5 most mobs killed by
    ///     <player>
    ///         " table per player who killed something. Columns: Name of mob | Amount | Highest hit received, and for
    ///         the server table also By who. Highest hit received is the biggest single hit (health removed) landed on
    ///         that kind of mob: by that player in a player's table, by anybody in the server table (and "By who" says
    ///         who). Every cell wraps instead of being cut.
    /// </summary>
    private bool BuildMobsKilled()
    {
        VisualElement content = _scroll.Content;
        bool details = _data.HasMobHitDetails;

        AddMobsKilledTable(content, "Top 5 most mobs killed on the server", GetTopFive(_data.MobKillsByType),
            _data.MobBestHits, true, details);

        foreach (ReportPlayer player in _killPlayers)
        {
            // The player's own best hits, in the same shape as the server's (the player is the one who landed every one
            // of them).
            var hits = new Dictionary<string, ReportMobHit>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, double> hit in player.MobBestHits)
            {
                hits[hit.Key] = new ReportMobHit { Damage = hit.Value, By = player.Name };
            }

            string title = "Top 5 most mobs killed by " + player.Name + (IsYou(player.Name) ? "  (you)" : string.Empty);
            AddMobsKilledTable(content, title, GetTopFive(player.MobKillsByType), hits, false, details);
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.BuildMobsKilled:41", Number2,
                    $"ReportWindow.BuildMobsKilled: returns true (line 41) - returns {true}");
            }

            return true;
        }
    }

    private void AddMobsKilledTable(VisualElement content, string title, KeyValuePair<string, int>[] top,
        Dictionary<string, ReportMobHit> hits, bool serverTable, bool details)
    {
        AddTableHeading(content, title);
        float nameMinWidth = NameColumnWidth(top);

        VisualElement head = MakeFlexRow("vdr-table-header");
        head.style.minHeight = HeaderHeight;
        head.Add(WrappedNameCell("Name of mob", "vdr-head-cell", null, nameMinWidth));
        head.Add(WrappedFixedCell("Amount", "vdr-head-cell", true, MobsAmountWidth, null));
        head.Add(WrappedFixedCell(Loc.T("vdr_col_hit_received"), "vdr-head-cell", true, MobsHitWidth, null));
        if (serverTable)
        {
            head.Add(WrappedFixedCell("By who", "vdr-head-cell", false, MobsByWhoWidth, null));
        }

        content.Add(head);

        if (top.Length == 0)
        {
            AddEmptyRow(content, "No mobs have been killed yet.");
        }

        for (int i = 0; i < top.Length; i++)
        {
            AddMobsKilledRow(content, top[i], i, nameMinWidth, UsableMobHit(details, hits, top[i].Key), serverTable);
        }

        content.Add(MakeBlock(TableGap));

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddMobsKilledTable", Number2,
                $"ReportWindow.AddMobsKilledTable: title={title}, rows={top.Length}, serverTable={serverTable}");
        }
    }

    private void AddMobsKilledRow(VisualElement content, KeyValuePair<string, int> entry, int index,
        float nameMinWidth, ReportMobHit hit, bool serverTable)
    {
        VisualElement row = MakeFlexRow(RowStyle(index));
        string hitText = hit != null ? Math.Round(hit.Damage).ToString("N0", Inv) : "-";

        row.Add(WrappedNameCell(entry.Key, "vdr-cell", null, nameMinWidth));
        row.Add(WrappedFixedCell(entry.Value.ToString("N0", Inv), "vdr-cell", true, MobsAmountWidth, null));
        row.Add(WrappedFixedCell(hitText, "vdr-cell", true, MobsHitWidth, null));

        if (serverTable)
        {
            bool hasWho = hit != null && !string.IsNullOrEmpty(hit.By);
            row.Add(WrappedFixedCell(hasWho ? hit.By : "-", "vdr-cell", false, MobsByWhoWidth,
                hasWho && IsYou(hit.By) ? "vdr-you" : null));
        }

        content.Add(row);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddMobsKilledRow", Number2,
                $"ReportWindow.AddMobsKilledRow: name={entry.Key}, amount={entry.Value}, hitText={hitText}");
        }
    }

    /// <summary>The mob's best hit when the report has details and it did damage, else null.</summary>
    private static ReportMobHit UsableMobHit(bool details, Dictionary<string, ReportMobHit> hits, string key)
    {
        ReportMobHit hit = null;
        if (details && hits != null)
        {
            hits.TryGetValue(key, out hit);
        }

        ReportMobHit usable = hit != null && hit.Damage > 0.0 ? hit : null;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.UsableMobHit", Number2,
                $"ReportWindow.UsableMobHit: returns {usable} (line 101) - key={key}, details={details}");
        }

        return usable;
    }

    /// <summary>The title wraps (a player's name can be long); it is at least one line high.</summary>
    private void AddTableHeading(VisualElement content, string title)
    {
        Label heading = MakeHeading(title);
        heading.style.whiteSpace = WhiteSpace.Normal;
        heading.style.textOverflow = TextOverflow.Clip;
        heading.style.minHeight = TableHeadingHeight;
        content.Add(heading);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddTableHeading", Number2, $"ReportWindow.AddTableHeading: title={title}");
        }
    }

    /// <summary>
    ///     The name column is never narrower than its longest name needs, so a name is not squeezed into a column of
    ///     its own too narrow for it; a name longer than the cap wraps onto a second line.
    /// </summary>
    private float NameColumnWidth(KeyValuePair<string, int>[] top)
    {
        float width = MobsNameMinWidthFloor;
        for (int i = 0; i < top.Length; i++)
        {
            width = Mathf.Max(width, EstimateTextWidth(top[i].Key));
        }

        width = Mathf.Min(width, MobsNameMinWidthCap);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.NameColumnWidth", Number2,
                $"ReportWindow.NameColumnWidth: returns {width} (line 80) - rows={top.Length}");
        }

        return width;
    }

    private void AddEmptyRow(VisualElement content, string text)
    {
        VisualElement none = MakeFlexRow(null);
        none.Add(WrappedCell(text, "vdr-cell", null));
        content.Add(none);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddEmptyRow", Number2, $"ReportWindow.AddEmptyRow: text={text}");
        }
    }

    private static string RowStyle(int index)
    {
        string style = (index & 1) == 0 ? "vdr-row-alt" : null;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.RowStyle", Number2,
                $"ReportWindow.RowStyle: returns {style} (line 90) - index={index}");
        }

        return style;
    }

    /// <summary>The player named for this key in the map, or null when the report has no details or no name.</summary>
    private static string NamedIn(bool details, Dictionary<string, string> map, string key)
    {
        string who = null;
        if (details && map != null)
        {
            map.TryGetValue(key, out who);
        }

        string named = string.IsNullOrEmpty(who) ? null : who;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.NamedIn", Number2,
                $"ReportWindow.NamedIn: returns {named} (line 120) - key={key}, details={details}");
        }

        return named;
    }

    /// <summary>
    ///     How much room the Mobs killed tab needs: one table for the server and one per player, each with at least one
    ///     row.
    /// </summary>
    private float MobsKilledContentHeight()
    {
        float height = MobsTableHeight(GetTopFive(_data.MobKillsByType).Length);
        foreach (ReportPlayer player in _killPlayers)
        {
            height += MobsTableHeight(GetTopFive(player.MobKillsByType).Length);
        }

        {
            float mobsKilledContentHeight = height;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MobsKilledContentHeight:110", Number2,
                    $"ReportWindow.MobsKilledContentHeight: returns {mobsKilledContentHeight} (line 110)");
            }

            return mobsKilledContentHeight;
        }
    }

    private static float MobsTableHeight(int rows)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MobsTableHeight", Number2, $"ReportWindow.MobsTableHeight(rows={rows})");
        }

        {
            float mobsTableHeight = TableHeadingHeight + HeaderHeight + Mathf.Max(1, rows) * RowHeight + TableGap;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MobsTableHeight:116", Number2,
                    $"ReportWindow.MobsTableHeight: returns {mobsTableHeight} (line 116)");
            }

            return mobsTableHeight;
        }
    }

    private static float EstimateTextWidth(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.EstimateTextWidth", Number2, $"ReportWindow.EstimateTextWidth(text={text})");
        }

        {
            float estimateTextWidth = (text == null ? 0 : text.Length) * EstimatedCharWidth + EstimatedCellPadding;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.EstimateTextWidth:122", Number2,
                    $"ReportWindow.EstimateTextWidth: returns {estimateTextWidth} (line 122)");
            }

            return estimateTextWidth;
        }
    }

    /// <summary>
    ///     The Killer mobs tab: "Top 5 mobs that killed players on the server" first, then one "Top 5 mobs that killed
    ///     <player>
    ///         " table per player who died to a mob. Columns: Name of mob | Amount, and for the server table also Most
    ///         deaths by whom: the player who died to that mob the most times (bosses are included). Cells wrap instead
    ///         of being cut with "...", and the name column is never narrower than its longest name needs (see
    ///         AddMobsKilledTable).
    /// </summary>
    private bool BuildKillerMobs()
    {
        VisualElement content = _scroll.Content;

        AddKillerMobsTable(content, "Top 5 mobs that killed players on the server", GetTopFive(_data.DeathsByMob),
            true);

        foreach (ReportPlayer player in _killerPlayers)
        {
            string title = "Top 5 mobs that killed " + player.Name + (IsYou(player.Name) ? "  (you)" : string.Empty);
            AddKillerMobsTable(content, title, GetTopFive(player.DeathsByMob), false);
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.BuildKillerMobs:144", Number2,
                    $"ReportWindow.BuildKillerMobs: returns true (line 144) - returns {true}");
            }

            return true;
        }
    }

    private void AddKillerMobsTable(VisualElement content, string title, KeyValuePair<string, int>[] top,
        bool serverTable)
    {
        AddTableHeading(content, title);
        float nameMinWidth = NameColumnWidth(top);

        VisualElement head = MakeFlexRow("vdr-table-header");
        head.style.minHeight = HeaderHeight;
        head.Add(WrappedNameCell("Name of mob", "vdr-head-cell", null, nameMinWidth));
        head.Add(WrappedFixedCell("Amount", "vdr-head-cell", true, MobsAmountWidth, null));
        if (serverTable)
        {
            head.Add(WrappedFixedCell("Most deaths by whom", "vdr-head-cell", false, MobsMostDeathsWidth, null));
        }

        content.Add(head);

        if (top.Length == 0)
        {
            AddEmptyRow(content, "No player has been killed by a mob yet.");
        }

        bool details = _data != null && _data.HasKillerMobDetails;

        for (int i = 0; i < top.Length; i++)
        {
            string who = serverTable ? NamedIn(details, _data.MobMostDeaths, top[i].Key) : null;
            AddKillerMobsRow(content, top[i], i, nameMinWidth, serverTable, who);
        }

        content.Add(MakeBlock(TableGap));

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddKillerMobsTable", Number2,
                $"ReportWindow.AddKillerMobsTable: title={title}, rows={top.Length}, serverTable={serverTable}");
        }
    }

    private void AddKillerMobsRow(VisualElement content, KeyValuePair<string, int> entry, int index,
        float nameMinWidth, bool serverTable, string who)
    {
        VisualElement row = MakeFlexRow(RowStyle(index));

        row.Add(WrappedNameCell(entry.Key, "vdr-cell", null, nameMinWidth));
        row.Add(WrappedFixedCell(entry.Value.ToString("N0", Inv), "vdr-cell", true, MobsAmountWidth, null));

        if (serverTable)
        {
            bool hasWho = who != null;
            row.Add(WrappedFixedCell(hasWho ? who : "-", "vdr-cell", false, MobsMostDeathsWidth,
                hasWho && IsYou(who) ? "vdr-you" : null));
        }

        content.Add(row);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddKillerMobsRow", Number2,
                $"ReportWindow.AddKillerMobsRow: name={entry.Key}, amount={entry.Value}, who={who}");
        }
    }

    /// <summary>
    ///     How much room the Killer mobs tab needs: one table for the server and one per player, each with at least one
    ///     row.
    /// </summary>
    private float KillerMobsContentHeight()
    {
        float height = MobsTableHeight(GetTopFive(_data.DeathsByMob).Length);
        foreach (ReportPlayer player in _killerPlayers)
        {
            height += MobsTableHeight(GetTopFive(player.DeathsByMob).Length);
        }

        {
            float killerMobsContentHeight = height;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.KillerMobsContentHeight:207", Number2,
                    $"ReportWindow.KillerMobsContentHeight: returns {killerMobsContentHeight} (line 207)");
            }

            return killerMobsContentHeight;
        }
    }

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
