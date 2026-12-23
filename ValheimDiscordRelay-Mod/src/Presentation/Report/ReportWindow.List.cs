// ReportWindow.List.cs - Rebuilds the column header and the rows of the current tab. Runs only when something ...

using System;
using KydlCore.Common;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Presentation.Report;

public sealed partial class ReportWindow
{
    // ---------------------------------------------------------------- the list under the tabs

    /// <summary>
    ///     Rebuilds the column header and the rows of the current tab. Runs only when something it shows has changed.
    /// </summary>
    private void RebuildList()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.RebuildList", LogSeconds,
                $"ReportWindow.RebuildList: _listDirty={_listDirty}, _builtTab={_builtTab}");
        }

        _listDirty = false;

        if (_builtTab >= 0)
        {
            _scrollOffsets[_builtTab] = _scroll.Offset;
        }

        _builtTab = _tab;

        _tableHeader.Clear();
        _scroll.Content.Clear();

        bool rankings = TabIsRankings();
        SetDisplay(_tableHeader, !rankings);
        _listHost.style.marginTop = rankings ? HeaderGap : 0f;

        string emptyText = string.Empty;
        bool hasRows = _data != null && BuildTab(out emptyText);
        SetDisplay(_scroll, hasRows);
        SetDisplay(_listMessage, !hasRows && _data != null);
        _listMessage.text = emptyText;
        _scroll.Offset = _scrollOffsets[_tab];

        // The new elements get their look from the style sheet.
        SkinTree(_tableHeader);
        SkinTree(_scroll.Content);
    }

    /// <summary>Fills the list of the current tab. Expected outcome: true when it has rows.</summary>
    private bool BuildTab(out string emptyText)
    {
        bool hasRows;
        switch (_tab)
        {
            case TabBosses:
                hasRows = BuildBossesTab();
                emptyText = "No bosses have been defeated this week.";
                break;

            case TabMobsKilled:
                hasRows = BuildMobsKilled();
                emptyText = "No mobs have been killed this week.";
                break;

            case TabKillerMobs:
                hasRows = BuildKillerMobs();
                emptyText = "No player has been killed by a mob this week.";
                break;

            case TabDeathCauses:
                hasRows = BuildDeathCauses();
                emptyText = "No player has died this week.";
                break;

            case TabHighestHits:
                hasRows = BuildHighestHits();
                emptyText = "No single-hit damage has been recorded this week.";
                break;

            default:
                hasRows = BuildPlayersTab();
                emptyText = "No players have been active this week.";
                break;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.BuildTab", LogSeconds, $"ReportWindow.BuildTab: tab={_tab}: returns {hasRows}");
        }

        return hasRows;
    }

    private bool BuildPlayersTab()
    {
        // Column headers: click to sort.
        _tableHeader.Add(MakeSortHeader(_hdrName, ColName, false, 0f));
        _tableHeader.Add(MakeSortHeader(_hdrKills, ColKills, true, ColMobsWidth));
        _tableHeader.Add(MakeSortHeader(_hdrBosses, ColBosses, true, ColBossesWidth));
        _tableHeader.Add(MakeSortHeader(_hdrDeaths, ColDeaths, true, ColDeathsWidth));
        _tableHeader.Add(MakeSortHeader(_hdrDamage, ColDamage, true, ColDamageWidth));

        int count = _rows.Count;
        if (count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.BuildPlayersTab:99", LogSeconds,
                    $"ReportWindow.BuildPlayersTab: returns false (line 99) - when count == 0: count={count}");
            }

            return false;
        }

        for (int i = 0; i < count; i++)
        {
            _scroll.Content.Add(MakePlayerRow(i, _rows[i]));
        }

        if (_data != null && _data.HiddenPlayers > 0)
        {
            VisualElement more = MakeRow(null);
            more.Add(RowCell("...and " + _data.HiddenPlayers.ToString("N0", Inv) + " more not shown",
                "vdr-cell", false, 0f, false, null));
            _scroll.Content.Add(more);
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.BuildPlayersTab:112", LogSeconds,
                    $"ReportWindow.BuildPlayersTab: returns true (line 112) - returns {true}");
            }

            return true;
        }
    }

    private VisualElement MakePlayerRow(int index, ReportPlayer player)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MakePlayerRow", LogSeconds,
                $"ReportWindow.MakePlayerRow(index={index}, player={player})");
        }

        bool isYou = IsYou(player.Name);
        bool isOnline = _online.Contains(player.Name);

        // As tall as its tallest cell: a long name wraps onto a second line instead of being cut off.
        VisualElement row = MakeFlexRow(RowStyleFor(isYou, index));

        string label = isYou ? player.Name + "  (you)" : player.Name;
        string nameState = null;
        if (isYou)
        {
            nameState = "vdr-you";
        }
        else if (isOnline)
        {
            nameState = "vdr-online";
        }
        else
        {
            // an offline player: the plain name style
        }

        row.Add(WrappedCell(label, "vdr-cell", nameState));
        row.Add(RowCell(player.MobKills.ToString("N0", Inv), "vdr-cell", true, ColMobsWidth, false, null));
        row.Add(RowCell(BossesKilledBy(player.Name).ToString("N0", Inv), "vdr-cell", true, ColBossesWidth, false,
            null));
        row.Add(RowCell(player.Deaths.ToString("N0", Inv), "vdr-cell", true, ColDeathsWidth, false,
            player.Deaths > 0 ? "vdr-death" : null));
        row.Add(RowCell(Math.Round(player.Damage).ToString("N0", Inv), "vdr-cell", true, ColDamageWidth, false, null));
        {
            VisualElement makePlayerRow = row;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MakePlayerRow:132", LogSeconds,
                    $"ReportWindow.MakePlayerRow: returns {makePlayerRow} (line 132)");
            }

            return makePlayerRow;
        }
    }

    /// <summary>
    ///     One row per boss kill of the week, newest first (the same boss killed twice is two rows): Boss | Killing
    ///     blow | Highest hit received | Kills | When. Kills is the number of players THAT boss killed before it fell
    ///     (the same player dying to it again counts again). Highest hit received is the biggest single hit it took,
    ///     with the player who landed it and the weapon. Both come from the server; a server of an older build does not
    ///     send them and the two columns then show "-".
    /// </summary>
    private bool BuildBossesTab()
    {
        _tableHeader.Add(RowCell(Loc.T("vdr_col_boss"), "vdr-head-cell", false, 0f, false, null));
        _tableHeader.Add(RowCell(Loc.T("vdr_col_killing_blow"), "vdr-head-cell", false, ColKillerWidth, false, null));
        _tableHeader.Add(RowCell(Loc.T("vdr_col_hit_received"), "vdr-head-cell", false, ColBossHitWidth, false, null));
        _tableHeader.Add(RowCell(Loc.T("vdr_col_kills"), "vdr-head-cell", true, ColBossKillsWidth, false, null));
        _tableHeader.Add(RowCell(Loc.T("vdr_col_when"), "vdr-head-cell", false, ColWhenWidth, false, null));

        bool details = _data != null && _data.HasBossDetails;
        for (int i = 0; i < _bossRows.Count; i++)
        {
            _scroll.Content.Add(MakeBossRow(i, _bossRows[i], details));
        }

        bool hasRows = _bossRows.Count > 0;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.BuildBossesTab", LogSeconds,
                $"ReportWindow.BuildBossesTab: {_bossRows.Count} row(s): returns {hasRows}");
        }

        return hasRows;
    }

    /// <summary>As tall as its tallest cell: a long name or a long weapon wraps onto a second line.</summary>
    private VisualElement MakeBossRow(int index, ReportBossKill kill, bool details)
    {
        VisualElement row = MakeFlexRow((index & 1) == 0 ? "vdr-row-alt" : null);
        string killer = string.IsNullOrEmpty(kill.Killer) ? "-" : kill.Killer;
        string hit = details ? FormatBossHit(kill) : "-";
        string kills = details ? kill.PlayerKills.ToString("N0", Inv) : "-";

        row.Add(WrappedCell(kill.Boss, "vdr-cell", null));
        row.Add(WrappedFixedCell(killer, "vdr-cell", false, ColKillerWidth, IsYou(kill.Killer) ? "vdr-you" : null));
        row.Add(WrappedFixedCell(hit, "vdr-cell", false, ColBossHitWidth, null));
        row.Add(WrappedFixedCell(kills, "vdr-cell", true, ColBossKillsWidth,
            details && kill.PlayerKills > 0 ? "vdr-death" : null));
        row.Add(WrappedFixedCell(kill.TimeUtc.ToLocalTime().ToString("ddd d MMM HH:mm", Inv), "vdr-cell", false,
            ColWhenWidth, null));
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MakeBossRow", LogSeconds,
                $"ReportWindow.MakeBossRow: index={index}, boss={kill.Boss}: returns {row}");
        }

        return row;
    }

    /// <summary>
    ///     "4,210 - Astrid (Iron sword)": the damage, then who landed the hit and with what. "-" when it is not known.
    /// </summary>
    private static string FormatBossHit(ReportBossKill kill)
    {
        string text = "-";
        if (kill.HighestHit > 0.0)
        {
            string by = string.IsNullOrEmpty(kill.HighestHitBy) ? string.Empty : " \u2014 " + kill.HighestHitBy;
            string weapon = string.IsNullOrEmpty(kill.HighestHitWeapon)
                ? string.Empty
                : " (" + kill.HighestHitWeapon + ")";
            text = Math.Round(kill.HighestHit).ToString("N0", Inv) + by + weapon;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.FormatBossHit", LogSeconds,
                $"ReportWindow.FormatBossHit: kill={kill}: returns {text}");
        }

        return text;
    }

    /// <summary>
    ///     The Highest hits tab: Player | Damage | Weapon | Enemy, one row per player, biggest hit first. Every text
    ///     cell wraps onto more lines instead of being cut with "...", and the row grows with its tallest cell. The
    ///     first three columns have a percentage width (the header uses the same ones, so the columns line up), the
    ///     Enemy column takes the rest of the row.
    /// </summary>
    private bool BuildHighestHits()
    {
        const float playerPct = 26f;
        const float damagePct = 12f;
        const float weaponPct = 30f;

        _tableHeader.Add(RowCell(Loc.T("vdr_col_player"), "vdr-head-cell", false, playerPct, true, null));
        _tableHeader.Add(RowCell(Loc.T("vdr_col_damage"), "vdr-head-cell", true, damagePct, true, null));
        _tableHeader.Add(RowCell(Loc.T("vdr_col_weapon"), "vdr-head-cell", false, weaponPct, true, null));
        _tableHeader.Add(RowCell(Loc.T("vdr_col_enemy"), "vdr-head-cell", false, 0f, false, null));

        int count = _hitRows.Count;
        if (count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.BuildHighestHits:224", LogSeconds,
                    $"ReportWindow.BuildHighestHits: returns false (line 224) - when count == 0: count={count}");
            }

            return false;
        }

        for (int i = 0; i < count; i++)
        {
            ReportPlayer player = _hitRows[i];
            bool isYou = IsYou(player.Name);

            // As tall as its tallest cell: a long player, weapon or enemy name wraps onto a second line.
            VisualElement row = MakeFlexRow(RowStyleFor(isYou, i));

            string weapon = string.IsNullOrEmpty(player.HighestHitWeapon) ? "Unknown weapon" : player.HighestHitWeapon;
            string enemy = string.IsNullOrEmpty(player.HighestHitEnemy) ? "Unknown enemy" : player.HighestHitEnemy;

            row.Add(WrappedPercentCell(player.Name, "vdr-cell", false, playerPct, isYou ? "vdr-you" : null));
            row.Add(WrappedPercentCell(Math.Round(player.HighestHitDamage).ToString("N0", Inv), "vdr-cell", true,
                damagePct, null));
            row.Add(WrappedPercentCell(weapon, "vdr-cell", false, weaponPct, null));
            row.Add(WrappedCell(enemy, "vdr-cell", null));
            _scroll.Content.Add(row);
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.BuildHighestHits:244", LogSeconds,
                    $"ReportWindow.BuildHighestHits: returns true (line 244) - returns {true}");
            }

            return true;
        }
    }
}
