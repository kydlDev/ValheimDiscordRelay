// ReportEmbedText.cs - Text of the weekly report fields (split out of ReportEmbedBuilder, release gate G04)

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>Text of the weekly report fields (split out of ReportEmbedBuilder, release gate G04).</summary>
internal static class ReportEmbedText
{
    /// <summary>
    ///     "4,210 - Astrid (Iron sword)": the damage, then who landed the hit and with what. "-" when it is not known.
    /// </summary>
    internal static string FormatBossHit(ReportBossKill kill)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.FormatBossHit", 2d, $"Column.FormatBossHit(kill={kill})");
        }

        if (kill.HighestHit <= 0.0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.FormatBossHit:365", 2d,
                    $"Column.FormatBossHit: returns \"-\" (line 365) - inputs (kill={kill})");
            }

            return "-";
        }

        string text = ReportEmbedBuilder.Number(Math.Round(kill.HighestHit));
        bool hasPlayer = !string.IsNullOrEmpty(kill.HighestHitBy);
        bool hasWeapon = !string.IsNullOrEmpty(kill.HighestHitWeapon);

        if (hasPlayer && hasWeapon)
        {
            string formatBossHit = text + " — " + BossCatalog.EscapeDiscordMarkdown(kill.HighestHitBy) + " (" +
                                   BossCatalog.EscapeDiscordMarkdown(kill.HighestHitWeapon) + ")";
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.FormatBossHit:372", 2d,
                    $"Column.FormatBossHit: returns {formatBossHit} (line 372)");
            }

            return formatBossHit;
        }

        if (hasPlayer)
        {
            string formatBossHitResult = text + " — " + BossCatalog.EscapeDiscordMarkdown(kill.HighestHitBy);
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.FormatBossHit:375", 2d,
                    $"Column.FormatBossHit: returns {formatBossHitResult} (line 375)");
            }

            return formatBossHitResult;
        }

        if (hasWeapon)
        {
            string formatBossHitValue = text + " (" + BossCatalog.EscapeDiscordMarkdown(kill.HighestHitWeapon) + ")";
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.FormatBossHit:378", 2d,
                    $"Column.FormatBossHit: returns {formatBossHitValue} (line 378)");
            }

            return formatBossHitValue;
        }

        {
            string formatBossHit2 = text;
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.FormatBossHit:380", 2d,
                    $"Column.FormatBossHit: returns {formatBossHit2} (line 380)");
            }

            return formatBossHit2;
        }
    }

    /// <summary>A Discord timestamp: every reader sees it in their own time zone.</summary>
    internal static string FormatWhen(DateTime timeUtc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.FormatWhen", 2d, $"Column.FormatWhen(timeUtc={timeUtc})");
        }

        long seconds = (timeUtc.Ticks - ReportEmbedBuilder.UnixEpochTicks) / TimeSpan.TicksPerSecond;
        {
            string formatWhen = "<t:" + seconds.ToString(CultureInfo.InvariantCulture) + ":f>";
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.FormatWhen:388", 2d, $"Column.FormatWhen: returns {formatWhen} (line 388)");
            }

            return formatWhen;
        }
    }

    internal static string BuildBossesValue(ReportSnapshot snapshot)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.BuildBossesValue", 2d, $"Column.BuildBossesValue(snapshot={snapshot})");
        }

        int total = snapshot.BossKills.Count;
        if (total == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.BuildBossesValue:411", 2d,
                    $"Column.BuildBossesValue: returns \"0\" (line 411) - inputs (snapshot={snapshot})");
            }

            return "0";
        }

        // Eikthyr, The Elder x2 ... in the order the bosses were first killed.
        var order = new List<string>();
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (ReportBossKill kill in snapshot.BossKills)
        {
            int existing;
            if (counts.TryGetValue(kill.Boss, out existing))
            {
                counts[kill.Boss] = existing + 1;
            }
            else
            {
                counts[kill.Boss] = 1;
                order.Add(kill.Boss);
            }
        }

        var names = new StringBuilder();
        foreach (string boss in order)
        {
            if (names.Length > 0)
            {
                names.Append(", ");
            }

            names.Append(BossCatalog.EscapeDiscordMarkdown(boss));

            int count = counts[boss];
            if (count > 1)
            {
                names.Append(" ×").Append(count.ToString(CultureInfo.InvariantCulture));
            }
        }

        string list = names.ToString();
        if (list.Length > ReportEmbedBuilder.MaxBossListChars)
        {
            list = list.Substring(0, ReportEmbedBuilder.MaxBossListChars - 1) + "…";
        }

        {
            string buildBossesValue = "**" + total.ToString(CultureInfo.InvariantCulture) + "**\n" + list;
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.BuildBossesValue:448", 2d,
                    $"Column.BuildBossesValue: returns {buildBossesValue} (line 448)");
            }

            return buildBossesValue;
        }
    }

    internal static string BuildTopDamageValue(ReportSnapshot snapshot)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.BuildTopDamageValue", 2d, $"Column.BuildTopDamageValue(snapshot={snapshot})");
        }

        ReportPlayer top = snapshot.TopDamage();
        if (top == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.BuildTopDamageValue:456", 2d,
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
