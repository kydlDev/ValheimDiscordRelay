// ReportWindow.Tables.cs - The Mobs killed tab: "Top 5 most mobs killed on the server" first, then one "Top 5 ...

using System;
using System.Collections.Generic;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Presentation.Report;

public sealed partial class ReportWindow
{
    /// <summary>
    ///     The Mobs killed tab: "Top 5 most mobs killed on the server" first, then one "Top 5 most mobs killed by
    ///     &lt;player&gt;" table per player who killed something. Columns: Name of mob | Amount | Highest hit received,
    ///     and for the server table also By who. Highest hit received is the biggest single hit (health removed) landed
    ///     on that kind of mob: by that player in a player's table, by anybody in the server table (and "By who" says
    ///     who). Every cell wraps instead of being cut.
    /// </summary>
    private bool BuildMobsKilled()
    {
        VisualElement content = _scroll.Content;
        bool details = _data.HasMobHitDetails;

        AddMobsKilledTable(content, Loc.T("vdr_title_kills"), GetTopFive(_data.MobKillsByType),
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

            string title = Loc.T("vdr_title_kills_by", player.Name) +
                           (IsYou(player.Name) ? "  " + Loc.T("vdr_you") : string.Empty);
            AddMobsKilledTable(content, title, GetTopFive(player.MobKillsByType), hits, false, details);
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.BuildMobsKilled:41", LogSeconds,
                    $"ReportWindow.BuildMobsKilled: returns true - returns {true}");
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
        head.Add(WrappedNameCell(Loc.T("vdr_col_mob"), "vdr-head-cell", null, nameMinWidth));
        head.Add(WrappedFixedCell(Loc.T("vdr_col_amount"), "vdr-head-cell", true, MobsAmountWidth, null));
        head.Add(WrappedFixedCell(Loc.T("vdr_col_hit_received"), "vdr-head-cell", true, MobsHitWidth, null));
        if (serverTable)
        {
            head.Add(WrappedFixedCell(Loc.T("vdr_col_by"), "vdr-head-cell", false, MobsByWhoWidth, null));
        }

        content.Add(head);

        if (top.Length == 0)
        {
            AddEmptyRow(content, Loc.T("vdr_none_mobs_yet"));
        }

        for (int i = 0; i < top.Length; i++)
        {
            AddMobsKilledRow(content, top[i], i, nameMinWidth, UsableMobHit(details, hits, top[i].Key), serverTable);
        }

        content.Add(MakeBlock(TableGap));

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddMobsKilledTable", LogSeconds,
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
            ModLog.Every("ReportWindow.AddMobsKilledRow", LogSeconds,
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
            ModLog.Every("ReportWindow.UsableMobHit", LogSeconds,
                $"ReportWindow.UsableMobHit: returns {usable} - key={key}, details={details}");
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
            ModLog.Every("ReportWindow.AddTableHeading", LogSeconds, $"ReportWindow.AddTableHeading: title={title}");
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
            ModLog.Every("ReportWindow.NameColumnWidth", LogSeconds,
                $"ReportWindow.NameColumnWidth: returns {width} - rows={top.Length}");
        }

        return width;
    }

    private void AddEmptyRow(VisualElement content, string entry)
    {
        VisualElement none = MakeFlexRow(null);
        none.Add(WrappedCell(entry, "vdr-cell", null));
        content.Add(none);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddEmptyRow", LogSeconds, $"ReportWindow.AddEmptyRow: entry={entry}");
        }
    }

    private static string RowStyle(int index)
    {
        string style = (index & 1) == 0 ? "vdr-row-alt" : null;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.RowStyle", LogSeconds,
                $"ReportWindow.RowStyle: returns {style} - index={index}");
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
            ModLog.Every("ReportWindow.NamedIn", LogSeconds,
                $"ReportWindow.NamedIn: returns {named} - key={key}, details={details}");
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
                ModLog.Every("ReportWindow.MobsKilledContentHeight:110", LogSeconds,
                    $"ReportWindow.MobsKilledContentHeight: returns {mobsKilledContentHeight}");
            }

            return mobsKilledContentHeight;
        }
    }

    private static float MobsTableHeight(int rows)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MobsTableHeight", LogSeconds, $"ReportWindow.MobsTableHeight(rows={rows})");
        }

        {
            float mobsTableHeight = TableHeadingHeight + HeaderHeight + Mathf.Max(1, rows) * RowHeight + TableGap;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MobsTableHeight:116", LogSeconds,
                    $"ReportWindow.MobsTableHeight: returns {mobsTableHeight}");
            }

            return mobsTableHeight;
        }
    }

    private static float EstimateTextWidth(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.EstimateTextWidth", LogSeconds, $"ReportWindow.EstimateTextWidth(text={text})");
        }

        {
            float estimateTextWidth = (text == null ? 0 : text.Length) * EstimatedCharWidth + EstimatedCellPadding;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.EstimateTextWidth:122", LogSeconds,
                    $"ReportWindow.EstimateTextWidth: returns {estimateTextWidth}");
            }

            return estimateTextWidth;
        }
    }

    /// <summary>
    ///     The Killer mobs tab: "Top 5 mobs that killed players on the server" first, then one "Top 5 mobs that killed
    ///     &lt;player&gt;" table per player who died to a mob. Columns: Name of mob | Amount, and for the server table
    ///     also Most deaths by whom: the player who died to that mob the most times (bosses are included). Cells wrap
    ///     instead of being cut with "...", and the name column is never narrower than its longest name needs (see
    ///     AddMobsKilledTable).
    /// </summary>
    private bool BuildKillerMobs()
    {
        VisualElement content = _scroll.Content;

        AddKillerMobsTable(content, Loc.T("vdr_title_killers"), GetTopFive(_data.DeathsByMob),
            true);

        foreach (ReportPlayer player in _killerPlayers)
        {
            string title = Loc.T("vdr_title_killers_of", player.Name) +
                           (IsYou(player.Name) ? "  " + Loc.T("vdr_you") : string.Empty);
            AddKillerMobsTable(content, title, GetTopFive(player.DeathsByMob), false);
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.BuildKillerMobs:144", LogSeconds,
                    $"ReportWindow.BuildKillerMobs: returns true - returns {true}");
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
        head.Add(WrappedNameCell(Loc.T("vdr_col_mob"), "vdr-head-cell", null, nameMinWidth));
        head.Add(WrappedFixedCell(Loc.T("vdr_col_amount"), "vdr-head-cell", true, MobsAmountWidth, null));
        if (serverTable)
        {
            head.Add(WrappedFixedCell(Loc.T("vdr_col_most_deaths"), "vdr-head-cell", false,
                MobsMostDeathsWidth, null));
        }

        content.Add(head);

        if (top.Length == 0)
        {
            AddEmptyRow(content, Loc.T("vdr_none_by_mob_yet"));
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
            ModLog.Every("ReportWindow.AddKillerMobsTable", LogSeconds,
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
            ModLog.Every("ReportWindow.AddKillerMobsRow", LogSeconds,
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
                ModLog.Every("ReportWindow.KillerMobsContentHeight:207", LogSeconds,
                    $"ReportWindow.KillerMobsContentHeight: returns {killerMobsContentHeight}");
            }

            return killerMobsContentHeight;
        }
    }
}
