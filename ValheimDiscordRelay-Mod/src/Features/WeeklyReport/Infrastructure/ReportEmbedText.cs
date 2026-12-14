// ReportEmbedText.cs - Text of the weekly report fields (split out of ReportEmbedBuilder, release gate G04)

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>Text of the weekly report fields (split out of ReportEmbedBuilder, release gate G04).</summary>
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class ReportEmbedText
{
    private const double Number2 = 2d;

    /// <summary>
    ///     "4,210 - Astrid (Iron sword)": the damage, then who landed the hit and with what. "-" when it is not known.
    /// </summary>
    internal static string FormatBossHit(ReportBossKill kill)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.FormatBossHit", Number2, $"Column.FormatBossHit(kill={kill})");
        }

        if (kill.HighestHit <= 0.0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.FormatBossHit:365", Number2,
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
                ModLog.Every("Column.FormatBossHit:372", Number2,
                    $"Column.FormatBossHit: returns {formatBossHit} (line 372)");
            }

            return formatBossHit;
        }

        if (hasPlayer)
        {
            string formatBossHitResult = text + " — " + BossCatalog.EscapeDiscordMarkdown(kill.HighestHitBy);
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.FormatBossHit:375", Number2,
                    $"Column.FormatBossHit: returns {formatBossHitResult} (line 375)");
            }

            return formatBossHitResult;
        }

        if (hasWeapon)
        {
            string formatBossHitValue = text + " (" + BossCatalog.EscapeDiscordMarkdown(kill.HighestHitWeapon) + ")";
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.FormatBossHit:378", Number2,
                    $"Column.FormatBossHit: returns {formatBossHitValue} (line 378)");
            }

            return formatBossHitValue;
        }

        {
            string formatBossHit2 = text;
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.FormatBossHit:380", Number2,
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
            ModLog.Every("Column.FormatWhen", Number2, $"Column.FormatWhen(timeUtc={timeUtc})");
        }

        long seconds = (timeUtc.Ticks - ReportEmbedBuilder.UnixEpochTicks) / TimeSpan.TicksPerSecond;
        {
            string formatWhen = "<t:" + seconds.ToString(CultureInfo.InvariantCulture) + ":f>";
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.FormatWhen:388", Number2, $"Column.FormatWhen: returns {formatWhen} (line 388)");
            }

            return formatWhen;
        }
    }

    internal static string BuildBossesValue(ReportSnapshot snapshot)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.BuildBossesValue", Number2, $"Column.BuildBossesValue(snapshot={snapshot})");
        }

        int total = snapshot.BossKills.Count;
        if (total == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.BuildBossesValue:411", Number2,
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
                ModLog.Every("Column.BuildBossesValue:448", Number2,
                    $"Column.BuildBossesValue: returns {buildBossesValue} (line 448)");
            }

            return buildBossesValue;
        }
    }

    internal static string BuildTopDamageValue(ReportSnapshot snapshot)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.BuildTopDamageValue", Number2, $"Column.BuildTopDamageValue(snapshot={snapshot})");
        }

        ReportPlayer top = snapshot.TopDamage();
        if (top == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.BuildTopDamageValue:456", Number2,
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
