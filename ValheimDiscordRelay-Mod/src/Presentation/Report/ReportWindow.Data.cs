// ReportWindow.Data.cs - Who is online and who this player is, so rows can be coloured. Names are matched the ...

using System;
using System.Collections.Generic;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Presentation.Report;

public sealed partial class ReportWindow
{
    private const double LogSeconds = 2d;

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
            ReadPresence(fresh, out localName);
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.RefreshPresence:48", LogSeconds,
                    $"ReportWindow.RefreshPresence: caught {caught.GetType().FullName}: {caught.Message}");
            }

            // Colouring is cosmetic: without it every row is simply drawn in the normal colour.
        }

        bool unchanged = fresh.SetEquals(_online) && string.Equals(localName, _localName, StringComparison.Ordinal);

        if (!unchanged)
        {
            _online.Clear();
            foreach (string name in fresh)
            {
                _online.Add(name);
            }

            _localName = localName;
            _listDirty = true;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.RefreshPresence", LogSeconds,
                $"ReportWindow.RefreshPresence: unchanged={unchanged}, online={_online.Count}, local={localName}");
        }
    }

    /// <summary>Adds everybody online to <paramref name="fresh" />; the local player's name comes out.</summary>
    private static void ReadPresence(HashSet<string> fresh, out string localName)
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.ReadPresence", LogSeconds,
                $"ReportWindow.ReadPresence: localName={localName}, online={fresh.Count}");
        }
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

        if (_data != null)
        {
            FillRows(_data);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.RebuildRows", LogSeconds,
                $"ReportWindow.RebuildRows: rows={_rows.Count}, bossRows={_bossRows.Count}");
        }
    }

    private void FillRows(ReportWindowData data)
    {
        _rows.AddRange(data.Players);

        CountBossKills(data);
        SplitPlayerLists(data);

        // The Killer mobs and Death causes tabs list the players who died most first.
        _killerPlayers.Sort(ByDeathsThenName);
        _deathPlayers.Sort(ByDeathsThenName);
        _hitRows.Sort(ByHighestHitThenName);
        _rows.Sort(RowComparison(_sortColumn, _sortDesc));

        // Newest boss kill first.
        for (int i = data.BossKills.Count - 1; i >= 0; i--)
        {
            _bossRows.Add(data.BossKills[i]);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.FillRows", LogSeconds,
                $"ReportWindow.FillRows: players={data.Players.Count}, bossKills={data.BossKills.Count}");
        }
    }

    /// <summary>"Bosses killed" of a player: the boss kills where that player landed the killing blow.</summary>
    private void CountBossKills(ReportWindowData data)
    {
        if (data.HasBossDetails)
        {
            // The server counted them over the whole period.
            foreach (ReportPlayer player in data.Players)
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
            foreach (ReportBossKill kill in data.BossKills)
            {
                if (!string.IsNullOrEmpty(kill.Killer))
                {
                    int count;
                    _bossKillsByPlayer.TryGetValue(kill.Killer, out count);
                    _bossKillsByPlayer[kill.Killer] = count + 1;
                }
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.CountBossKills", LogSeconds,
                $"ReportWindow.CountBossKills: hasDetails={data.HasBossDetails}, players={_bossKillsByPlayer.Count}");
        }
    }

    /// <summary>
    ///     The lists behind the Highest hits, Mobs killed, Killer mobs and Death causes tabs: only players who have
    ///     something to show.
    /// </summary>
    private void SplitPlayerLists(ReportWindowData data)
    {
        foreach (ReportPlayer player in data.Players)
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.SplitPlayerLists", LogSeconds,
                $"ReportWindow.SplitPlayerLists: hits={_hitRows.Count}, kills={_killPlayers.Count}, " +
                $"killers={_killerPlayers.Count}, deaths={_deathPlayers.Count}");
        }
    }

    private static int ByDeathsThenName(ReportPlayer a, ReportPlayer b)
    {
        int byDeaths = b.Deaths.CompareTo(a.Deaths);
        int result = byDeaths != 0 ? byDeaths : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.ByDeathsThenName", LogSeconds,
                $"ReportWindow.ByDeathsThenName: returns {result} (line 163)");
        }

        return result;
    }

    private static int ByHighestHitThenName(ReportPlayer a, ReportPlayer b)
    {
        int byDamage = b.HighestHitDamage.CompareTo(a.HighestHitDamage);
        int result = byDamage != 0 ? byDamage : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.ByHighestHitThenName", LogSeconds,
                $"ReportWindow.ByHighestHitThenName: returns {result} (line 198)");
        }

        return result;
    }

    /// <summary>The order of the player table for the chosen column; equal rows go by name.</summary>
    private Comparison<ReportPlayer> RowComparison(int column, bool descending)
    {
        Comparison<ReportPlayer> comparison = (a, b) => CompareRows(a, b, column, descending);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.RowComparison", LogSeconds,
                $"ReportWindow.RowComparison: column={column}, descending={descending}");
        }

        return comparison;
    }

    private int CompareRows(ReportPlayer a, ReportPlayer b, int column, bool descending)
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

        if (result == 0)
        {
            result = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.CompareRows", LogSeconds,
                $"ReportWindow.CompareRows: returns {result} (line 245) - column={column}, descending={descending}");
        }

        return result;
    }

    private void UpdateHeaderLabels()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.UpdateHeaderLabels", LogSeconds,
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
            ModLog.Every("ReportWindow.SortMark", LogSeconds, $"ReportWindow.SortMark(column={column})");
        }

        if (column != _sortColumn)
        {
            string sortMark = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.SortMark:195", LogSeconds,
                    $"ReportWindow.SortMark: returns {sortMark} (line 195)");
            }

            return sortMark;
        }

        {
            string sortMarkResult = _sortDesc ? "  v" : "  ^";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.SortMark:197", LogSeconds,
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
                    ModLog.Every("ReportWindow.RebuildTexts:213", LogSeconds,
                        $"ReportWindow.RebuildTexts: returns (line 213) - when data == null: data={data}");
                }

                return;
            }
        }

        string server = string.IsNullOrEmpty(data.ServerName) ? "Valheim Server" : data.ServerName;
        string range = data.StartUtc.ToLocalTime().ToString("d MMM", Inv) + " - " +
                       data.EndUtc.ToLocalTime().ToString("d MMM yyyy", Inv);

        _subtitleText = server + "   |   " + range;

        TimeSpan left = data.NextDueUtc - KyClock.UtcNow;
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
            ModLog.Every("ReportWindow.FormatSpan", LogSeconds, $"ReportWindow.FormatSpan(span={span})");
        }

        if (span.TotalDays >= 1.0)
        {
            string formatSpan = ((int)span.TotalDays).ToString(Inv) + "d " + span.Hours.ToString(Inv) + "h";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.FormatSpan:239", LogSeconds,
                    $"ReportWindow.FormatSpan: returns {formatSpan} (line 239)");
            }

            return formatSpan;
        }

        if (span.TotalHours >= 1.0)
        {
            string toString = span.Hours.ToString(Inv) + "h " + span.Minutes.ToString(Inv) + "m";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.FormatSpan:242", LogSeconds,
                    $"ReportWindow.FormatSpan: returns {toString} (line 242)");
            }

            return toString;
        }

        {
            string max = Math.Max(1, span.Minutes).ToString(Inv) + "m";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.FormatSpan:244", LogSeconds,
                    $"ReportWindow.FormatSpan: returns {max} (line 244)");
            }

            return max;
        }
    }

    private static string Truncate(string text, int maxChars)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.Truncate", LogSeconds, $"ReportWindow.Truncate(text={text}, " +
                                                              $"maxChars={maxChars})");
        }

        if (string.IsNullOrEmpty(text))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.Truncate:251", LogSeconds,
                    $"ReportWindow.Truncate: returns \"?\" (line 251) - inputs (text={text}, maxChars={maxChars})");
            }

            return "?";
        }

        if (text.Length <= maxChars)
        {
            string truncate = text;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.Truncate:254", LogSeconds,
                    $"ReportWindow.Truncate: returns {truncate} (line 254)");
            }

            return truncate;
        }

        {
            string truncateResult = text.Substring(0, maxChars - 3) + "...";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.Truncate:256", LogSeconds,
                    $"ReportWindow.Truncate: returns {truncateResult} (line 256)");
            }

            return truncateResult;
        }
    }
}
