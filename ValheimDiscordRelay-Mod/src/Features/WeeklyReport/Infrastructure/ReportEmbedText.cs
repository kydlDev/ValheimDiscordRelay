// ReportEmbedText.cs - Text of the weekly report fields (split out of ReportEmbedBuilder, release gate G04)

using System;
using System.Collections.Generic;
using System.Globalization;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>Text of the weekly report fields (split out of ReportEmbedBuilder, release gate G04).</summary>
internal static class ReportEmbedText
{
    private const double LogSeconds = 2d;

    /// <summary>
    ///     "4,210 - Astrid (Iron sword)": the damage, then who landed the hit and with what. "-" when it is not known.
    /// </summary>
    internal static string FormatBossHit(ReportBossKill kill)
    {
        string text = "-";
        if (kill.HighestHit > 0.0)
        {
            string by = string.IsNullOrEmpty(kill.HighestHitBy)
                ? string.Empty
                : " - " + BossCatalog.EscapeDiscordMarkdown(kill.HighestHitBy);
            string weapon = string.IsNullOrEmpty(kill.HighestHitWeapon)
                ? string.Empty
                : " (" + BossCatalog.EscapeDiscordMarkdown(kill.HighestHitWeapon) + ")";
            text = ReportEmbedBuilder.Number(Math.Round(kill.HighestHit)) + by + weapon;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedText.FormatBossHit", LogSeconds,
                $"ReportEmbedText.FormatBossHit: kill={kill}: returns {text}");
        }

        return text;
    }

    /// <summary>A Discord timestamp: every reader sees it in their own time zone.</summary>
    internal static string FormatWhen(DateTimeOffset timeUtc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.FormatWhen", LogSeconds, $"Column.FormatWhen(timeUtc={timeUtc})");
        }

        long seconds = (timeUtc.Ticks - ReportEmbedBuilder.UnixEpochTicks) / TimeSpan.TicksPerSecond;
        {
            string formatWhen = "<t:" + seconds.ToString(CultureInfo.InvariantCulture) + ":f>";
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.FormatWhen:388", LogSeconds, $"Column.FormatWhen: returns {formatWhen} (line " +
                                                                  $"388)");
            }

            return formatWhen;
        }
    }

    internal static string BuildBossesValue(ReportSnapshot snapshot)
    {
        int total = snapshot.BossKills.Count;
        string value = "0";
        if (total > 0)
        {
            string list = BossList(snapshot.BossKills);
            if (list.Length > ReportEmbedBuilder.MaxBossListChars)
            {
                list = list.Substring(0, ReportEmbedBuilder.MaxBossListChars - 1) + ".";
            }

            value = "**" + total.ToString(CultureInfo.InvariantCulture) + "**\n" + list;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedText.BuildBossesValue", LogSeconds,
                $"ReportEmbedText.BuildBossesValue: returns {value}");
        }

        return value;
    }

    /// <summary>Eikthyr, The Elder x2 ... in the order the bosses were first killed.</summary>
    private static string BossList(List<ReportBossKill> kills)
    {
        var order = new List<string>();
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (ReportBossKill kill in kills)
        {
            int existing;
            if (!counts.TryGetValue(kill.Boss, out existing))
            {
                order.Add(kill.Boss);
            }

            counts[kill.Boss] = existing + 1;
        }

        string list = string.Join(", ", order.ConvertAll(boss => BossCatalog.EscapeDiscordMarkdown(boss) +
                                                                 (counts[boss] > 1
                                                                     ? " x" + counts[boss]
                                                                         .ToString(CultureInfo.InvariantCulture)
                                                                     : string.Empty)));
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedText.BossList", LogSeconds, $"ReportEmbedText.BossList: returns {list}");
        }

        return list;
    }

    internal static string BuildTopDamageValue(ReportSnapshot snapshot)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.BuildTopDamageValue", LogSeconds, $"Column.BuildTopDamageValue(snapshot={snapshot})");
        }

        ReportPlayer top = snapshot.TopDamage();
        if (top == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.BuildTopDamageValue:456", LogSeconds,
                    $"Column.BuildTopDamageValue: returns \"No damage recorded\" (line 456) - inputs " +
                    $"(snapshot={snapshot})");
            }

            return "No damage recorded";
        }

        return "**" + BossCatalog.EscapeDiscordMarkdown(top.Name) + "**\n" +
               ReportEmbedBuilder.Number(Math.Round(top.Damage)) + " damage";
    }

    /// <summary>
    ///     The five biggest entries: highest count first, ties alphabetical (the same order as the window).
    /// </summary>
    internal static List<KeyValuePair<string, int>> TopFive(Dictionary<string, int> counts)
    {
        var rows = new List<KeyValuePair<string, int>>(counts);
        rows.Sort((a, b) =>
        {
            int byCount = b.Value.CompareTo(a.Value);
            return byCount != 0 ? byCount : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
        });

        if (rows.Count > ReportEmbedBuilder.TopCount)
        {
            rows.RemoveRange(ReportEmbedBuilder.TopCount, rows.Count - ReportEmbedBuilder.TopCount);
        }

        return rows;
    }
}
