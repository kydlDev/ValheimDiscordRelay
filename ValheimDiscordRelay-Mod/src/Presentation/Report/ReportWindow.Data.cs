// ReportWindow.Data.cs - Who is online and who this player is, so rows can be coloured. Names are matched the ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Presentation.Report;

[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S6354:Use a testable date/time provider",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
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
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
public sealed partial class ReportWindow
{
    private const double Number2 = 2d;

    // ---------------------------------------------------------------- data preparation

    /// <summary>
    ///     Who is online and who this player is, so rows can be coloured. Names are matched the way the statistics
    ///     store them. A change rebuilds the list (the colours are part of the rows).
    /// </summary>
    private void RefreshPresence()
    {
        _nextPresenceRefresh = Time.unscaledTime + PresenceRefreshSeconds;

        var fresh = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string localName = string.Empty;

        try
        {
            Player local = Player.m_localPlayer;
            localName = (local != null ? ReportStats.NormalizeName(local.GetPlayerName()) : null) ?? string.Empty;

            ZNet znet = ZNet.instance;
            if (znet != null)
            {
                foreach (ZNet.PlayerInfo info in znet.GetPlayerList())
                {
                    string name = ReportStats.NormalizeName(info.m_name);
                    if (name != null)
                    {
                        fresh.Add(name);
                    }
                }
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindow.Data.45: caught {caught.GetType().FullName}: {caught.Message}");
            }
            // Colouring is cosmetic: without it every row is simply drawn in the normal colour.
        }

        if (fresh.SetEquals(_online) && string.Equals(localName, _localName, StringComparison.Ordinal))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.RefreshPresence:52", Number2,
                    $"ReportWindow.RefreshPresence: returns (line 52) - when fresh.SetEquals(_online) && " +
                    $"string.Equals(localName, _localName, StringCompariso: _online={_online}, " +
                    $"localName={localName}, _localName={_localName}, " +
                    $"StringComparison.Ordinal={StringComparison.Ordinal}");
            }

            return;
        }

        _online.Clear();
        foreach (string name in fresh)
        {
            _online.Add(name);
        }

        _localName = localName;
        _listDirty = true;
    }

    private void RebuildRows()
    {
        _rows.Clear();
        _bossRows.Clear();
        _hitRows.Clear();
        _killPlayers.Clear();
        _killerPlayers.Clear();
        _deathPlayers.Clear();
        _bossKillsByPlayer.Clear();
        _topCache.Clear();
        _listDirty = true;

        if (_data == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.RebuildRows:76", Number2,
                    $"ReportWindow.RebuildRows: returns (line 76) - when _data == null: _data={_data}");
            }

            return;
        }

        _rows.AddRange(_data.Players);

        // "Bosses killed" of a player: the boss kills where that player landed the killing blow.
        if (_data.HasBossDetails)
        {
            // The server counted them over the whole period.
            foreach (ReportPlayer player in _data.Players)
            {
                if (player.BossesKilled > 0)
                {
                    _bossKillsByPlayer[player.Name] = player.BossesKilled;
                }
            }
        }
        else
        {
            // A server of an older build does not send the counts: work them out from the boss list that came with the
            // reply (the newest 50 boss kills).
            foreach (ReportBossKill kill in _data.BossKills)
            {
                if (string.IsNullOrEmpty(kill.Killer))
                {
                    continue;
                }

                int count;
                _bossKillsByPlayer.TryGetValue(kill.Killer, out count);
                _bossKillsByPlayer[kill.Killer] = count + 1;
            }
        }

        // The lists behind the Highest hits, Mobs killed, Killer mobs and Death causes tabs: only players who have
        // something to show.
        foreach (ReportPlayer player in _data.Players)
        {
            if (player.HighestHitDamage > 0.0)
            {
                _hitRows.Add(player);
            }

            if (player.MobKillsByType.Count > 0)
            {
                _killPlayers.Add(player);
            }

            if (player.DeathsByMob.Count > 0)
            {
                _killerPlayers.Add(player);
            }

            if (player.DeathCauses.Count > 0)
            {
                _deathPlayers.Add(player);
            }
        }

        // The Killer mobs tab lists the players who died most first.
        _killerPlayers.Sort((a, b) =>
        {
            int byDeaths = b.Deaths.CompareTo(a.Deaths);
            {
                int rebuildRows = byDeaths != 0
                    ? byDeaths
                    : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.RebuildRows:125", Number2,
                        $"ReportWindow.RebuildRows: returns {rebuildRows} (line 125)");
                }

                return rebuildRows;
            }
        });

        // The Death causes tab too: the players who died most first.
        _deathPlayers.Sort((a, b) =>
        {
            int byDeaths = b.Deaths.CompareTo(a.Deaths);
            {
                int rebuildRowsResult = byDeaths != 0
                    ? byDeaths
                    : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.RebuildRows:132", Number2,
                        $"ReportWindow.RebuildRows: returns {rebuildRowsResult} (line 132)");
                }

                return rebuildRowsResult;
            }
        });

        _hitRows.Sort((a, b) =>
        {
            int byDamage = b.HighestHitDamage.CompareTo(a.HighestHitDamage);
            {
                int rebuildRowsValue = byDamage != 0
                    ? byDamage
                    : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.RebuildRows:138", Number2,
                        $"ReportWindow.RebuildRows: returns {rebuildRowsValue} (line 138)");
                }

                return rebuildRowsValue;
            }
        });

        int column = _sortColumn;
        bool descending = _sortDesc;

        _rows.Sort((a, b) =>
        {
            int result;
            switch (column)
            {
                case ColKills:
                    result = a.MobKills.CompareTo(b.MobKills);
                    break;
                case ColBosses:
                    result = BossesKilledBy(a.Name).CompareTo(BossesKilledBy(b.Name));
                    break;
                case ColDeaths:
                    result = a.Deaths.CompareTo(b.Deaths);
                    break;
                case ColDamage:
                    result = a.Damage.CompareTo(b.Damage);
                    break;
                default:
                    result = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    break;
            }

            if (descending)
            {
                result = -result;
            }

            if (result != 0)
            {
                int rebuildRows2 = result;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.RebuildRows:170", Number2,
                        $"ReportWindow.RebuildRows: returns {rebuildRows2} (line 170)");
                }

                return rebuildRows2;
            }

            {
                int rebuildRows3 = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.RebuildRows:172", Number2,
                        $"ReportWindow.RebuildRows: returns {rebuildRows3} (line 172)");
                }

                return rebuildRows3;
            }
        });

        // Newest boss kill first.
        for (int i = _data.BossKills.Count - 1; i >= 0; i--)
        {
            _bossRows.Add(_data.BossKills[i]);
        }
    }

    private void UpdateHeaderLabels()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.UpdateHeaderLabels", Number2,
                $"ReportWindow.UpdateHeaderLabels: _hdrName={_hdrName}, _hdrKills={_hdrKills}");
        }

        _hdrName = Loc.T("vdr_col_player") + SortMark(ColName);
        _hdrKills = "Mobs Killed" + SortMark(ColKills);
        _hdrBosses = "Bosses killed" + SortMark(ColBosses);
        _hdrDeaths = "Deaths" + SortMark(ColDeaths);
        _hdrDamage = "Total Damage" + SortMark(ColDamage);
        _listDirty = true;
    }

    private string SortMark(int column)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.SortMark", Number2, $"ReportWindow.SortMark(column={column})");
        }

        if (column != _sortColumn)
        {
            string sortMark = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.SortMark:195", Number2,
                    $"ReportWindow.SortMark: returns {sortMark} (line 195)");
            }

            return sortMark;
        }

        {
            string sortMarkResult = _sortDesc ? "  v" : "  ^";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.SortMark:197", Number2,
                    $"ReportWindow.SortMark: returns {sortMarkResult} (line 197)");
            }

            return sortMarkResult;
        }
    }

    /// <summary>
    ///     The header lines under the title. Rebuilt every second because of the "next report in ..." countdown.
    /// </summary>
    private void RebuildTexts()
    {
        _nextTextRebuild = Time.unscaledTime + 1f;

        ReportWindowData data = _data;
        if (data == null)
        {
            _subtitleText = string.Empty;
            _nextReportText = string.Empty;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.RebuildTexts:213", Number2,
                        $"ReportWindow.RebuildTexts: returns (line 213) - when data == null: data={data}");
                }

                return;
            }
        }

        string server = string.IsNullOrEmpty(data.ServerName) ? "Valheim Server" : data.ServerName;
        string range = data.StartUtc.ToLocalTime().ToString("d MMM", Inv) + " - " +
                       data.EndUtc.ToLocalTime().ToString("d MMM yyyy", Inv);

        _subtitleText = server + "   |   " + range;

        TimeSpan left = data.NextDueUtc - DateTime.UtcNow;
        if (left <= TimeSpan.Zero)
        {
            _nextReportText = "Next report: any moment now";
        }
        else
        {
            _nextReportText = "Next report: " +
                              data.NextDueUtc.ToLocalTime().ToString("ddd d MMM, HH:mm", Inv) +
                              " your time (in " + FormatSpan(left) + ")";
        }
    }

    private static string FormatSpan(TimeSpan span)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.FormatSpan", Number2, $"ReportWindow.FormatSpan(span={span})");
        }

        if (span.TotalDays >= 1.0)
        {
            string formatSpan = ((int)span.TotalDays).ToString(Inv) + "d " + span.Hours.ToString(Inv) + "h";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.FormatSpan:239", Number2,
                    $"ReportWindow.FormatSpan: returns {formatSpan} (line 239)");
            }

            return formatSpan;
        }

        if (span.TotalHours >= 1.0)
        {
            string toString = span.Hours.ToString(Inv) + "h " + span.Minutes.ToString(Inv) + "m";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.FormatSpan:242", Number2,
                    $"ReportWindow.FormatSpan: returns {toString} (line 242)");
            }

            return toString;
        }

        {
            string max = Math.Max(1, span.Minutes).ToString(Inv) + "m";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.FormatSpan:244", Number2,
                    $"ReportWindow.FormatSpan: returns {max} (line 244)");
            }

            return max;
        }
    }

    private static string Truncate(string text, int maxChars)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.Truncate", Number2, $"ReportWindow.Truncate(text={text}, maxChars={maxChars})");
        }

        if (string.IsNullOrEmpty(text))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.Truncate:251", Number2,
                    $"ReportWindow.Truncate: returns \"?\" (line 251) - inputs (text={text}, maxChars={maxChars})");
            }

            return "?";
        }

        if (text.Length <= maxChars)
        {
            string truncate = text;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.Truncate:254", Number2,
                    $"ReportWindow.Truncate: returns {truncate} (line 254)");
            }

            return truncate;
        }

        {
            string truncateResult = text.Substring(0, maxChars - 3) + "...";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.Truncate:256", Number2,
                    $"ReportWindow.Truncate: returns {truncateResult} (line 256)");
            }

            return truncateResult;
        }
    }
}
